using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Evaluates and executes AI turns using piece-specific utility heuristics
/// combined with depth-bounded lookahead over a simulated board state.
/// </summary>
public class AIManager : MonoBehaviour
{
    public static AIManager Instance;
    private const float KILL_BONUS = 50.0f;
    private const float WEAKEST_TARGET_BONUS = 10.0f;
    private const int LOW_SCORE_LOOKAHEAD_THRESHOLD = 50;
    private const int MAX_LOOKAHEAD_DEPTH = 2;

    void Awake() => Instance = this;

    private class AdjacentAttackMove
    {
        public Vector2Int firstMove;
        public Piece pieceToAdjacentAttack;
        public float movePoints = float.MinValue;
        public bool willDie = false;
        public int numMovesThoughtAhead = 1;
        public MoveType moveType;

        public AdjacentAttackMove(Vector2Int move, Piece piece, float movePoints, bool willDie = false)
        {
            this.firstMove = move;
            this.pieceToAdjacentAttack = piece;
            this.movePoints = movePoints;
            this.willDie = willDie;
        }
    }

    public IEnumerator ExecuteAITurn(Piece piece)
    {
        AdjacentAttackMove bestMove = CalculateBestMove(piece);

        if (bestMove != null)
        {
            yield return StartCoroutine(piece.MakeMove(bestMove.firstMove));

            if (bestMove.pieceToAdjacentAttack)
            {
                yield return StartCoroutine(piece.MakeMove(bestMove.pieceToAdjacentAttack.currentPos));
            }
        }

        yield return new WaitForSeconds(0.5f);

        if (GameManager.Instance.combatMode &&
            GameManager.Instance.currentTurnPiece != null &&
            GameManager.Instance.currentTurnPiece.team == Team.Black)
        {
            GameManager.Instance.EndTurn();
        }
    }

    private AdjacentAttackMove CalculateBestMove(Piece piece)
    {
        GridManager.UpdateSimulatedPieceRegistry();
        return CalculateBestMove(new PieceStateSnapshot(piece));
    }

    private AdjacentAttackMove CalculateBestMove(PieceStateSnapshot pieceState, int recursionIndex = 1)
    {
        var (
            DIRECT_ATTACK_MOVE_POINTS_SCALER,
            ADJACENT_ATTACK_MOVE_POINTS_SCALER,
            SAFETY_SCALER,
            DEATH_PENALTY_SCALER,
            DISTANCE_SCALER) = AIBehavior.GetByPieceType(pieceState.pieceType);

        List<Piece> whitePieces = GridManager.GetPiecesByTeam(Team.White);
        List<Vector2Int> nonAttackMoves = GridManager.GetMovesByType(pieceState, MoveType.MOVE, recursionIndex > 1);

        // 1. BASELINE MOVE
        AdjacentAttackMove bestMove = GetBestNonAttackingMove(pieceState, nonAttackMoves, recursionIndex);
        if (bestMove == null)
        {
            Debug.LogError($"Recursion index: {recursionIndex}");
            Debug.LogError($"No best move found in {nonAttackMoves.Count} moves!");
            string allPiecesStr = "All Pieces: ";
            foreach (PieceStateSnapshot p in GridManager.GetAllSimulatedPieces())
            {
                allPiecesStr += $"{p.pieceType} at {p.currentPos}\n ";
            }
            Debug.LogError(allPiecesStr);
            
            string movesStr = $"Moves for {pieceState.pieceType} at {pieceState.currentPos}: ";
            foreach (KeyValuePair<Vector2Int, MoveType> mv in GridManager.GetPossibleMoves(pieceState, recursionIndex > 1))
            {
                movesStr += $"{mv.Key}, {mv.Value}\n ";
            }
            Debug.LogError(movesStr);
        }
        float currentDamageThreat = CalculatePotentialDamageAt(pieceState.currentPos, whitePieces, recursionIndex);

        // 2. DIRECT ATTACK (Bounce Back)
        List<Vector2Int> attackMoves = GridManager.GetMovesByType(pieceState, MoveType.ATTACK, recursionIndex > 1);
        AdjacentAttackMove directMove = null;
        float bestTargetHp = -1, dAtkScore = 0, dSafety = 0, dDistance = 0, dDeath = 0;

        if (attackMoves.Count > 0)
        {
            Piece weakestTarget = GetWeakestTarget(GridManager.GetPiecesAt(attackMoves));
            foreach (Vector2Int move in attackMoves)
            {
                float killBonus = 0;
                bool willDie = false;
                Piece targetPiece = GridManager.GetPieceAt(move);
                if (targetPiece != null)
                {
                    float weakestTargetBonus = targetPiece.Equals(weakestTarget) ? WEAKEST_TARGET_BONUS : 0;
                    float damageThreat = 0, safety = 0, distScore = 0, atkScore = 0, deathPenalty = 0;
                    Vector2Int newPos = pieceState.currentPos;
                    if (targetPiece.Stats.currentHp > pieceState.attackDamage)
                    {
                        damageThreat = currentDamageThreat;
                    }
                    else
                    {
                        damageThreat = CalculatePotentialDamageAtAfterKill(move, whitePieces, targetPiece, recursionIndex);
                        // KILL BONUS
                        killBonus = KILL_BONUS * PieceStatsCalculator.GetPieceValue(targetPiece.pieceType);
                        newPos = targetPiece.currentPos;
                    }

                    // 1. ATTACK SCORE
                    atkScore = DIRECT_ATTACK_MOVE_POINTS_SCALER * pieceState.attackDamage;
                    // 2. DISTANCE SCORE
                    distScore = (GetMinDistanceToAnEnemy(pieceState.currentPos, whitePieces) -
                                 GetMinDistanceToAnEnemy(newPos, whitePieces)) * DISTANCE_SCALER;
                    // 3. SAFETY PENALTY
                    safety = (damageThreat - currentDamageThreat) * SAFETY_SCALER;
                    // 4. DEATH PENALTY
                    if (damageThreat >= pieceState.currentHP)
                    {
                        deathPenalty = DEATH_PENALTY_SCALER * PieceStatsCalculator.GetPieceValue(pieceState.pieceType);
                        willDie = true;
                    }

                    float directScore = CalculateScore(atkScore, distScore, safety, deathPenalty, killBonus, weakestTargetBonus);
                    Debug.Log($"{pieceState.pieceType} considering attacking to {move} for {directScore} points");

                    if (directMove == null || directScore > directMove.movePoints)
                    {
                        directMove = new AdjacentAttackMove(move, null, directScore, willDie);
                        directMove.moveType = MoveType.DIRECT_ATTACK;
                        bestTargetHp = targetPiece.Stats.currentHp;
                        dAtkScore = atkScore;
                        dDistance = distScore;
                        dSafety = safety;
                        dDeath = deathPenalty;
                    }
                    // The minHP here is the currentHP of the weakest target considered so far.
                }
            }
            if (directMove != null) { // Only log if a direct move was found
                LogScore($"[Moves ahead: {recursionIndex}] {pieceState.pieceType} direct atk {GridManager.GetPieceAt(directMove.firstMove)} at {directMove.firstMove}", bestTargetHp, dAtkScore, dDistance, dSafety, dDeath, directMove.movePoints, recursionIndex);
            }
        }

        // 5. FINAL COMPARISON
        if (bestMove == null || (directMove != null && directMove.movePoints > bestMove.movePoints))
        {
            bestMove = directMove;
        }

        if (bestMove is null) return null;
        // Since the piece will die no matter what, remove the death penalty
        if (bestMove.willDie)
        {
            bestMove.movePoints += DEATH_PENALTY_SCALER * PieceStatsCalculator.GetPieceValue(pieceState.pieceType);
        }

        if (recursionIndex == 1)
        {
            FileWriter.Write($"<b>Initial AI DECISION ({pieceState.pieceType}<{pieceState.currentPos}>):</b> Winner is <color=yellow>{bestMove.moveType}</color> to {bestMove.firstMove} (Final Score: {bestMove.movePoints:F1})");
        }

        // Low point move
        if (bestMove.moveType == MoveType.MOVE && bestMove.movePoints <= LOW_SCORE_LOOKAHEAD_THRESHOLD && recursionIndex <= MAX_LOOKAHEAD_DEPTH)
        {
            FileWriter.Write($"No good move found, looking ahead for the {recursionIndex + 1}th time");
            float futureBestMovePoints = bestMove.movePoints;
            foreach (Vector2Int move in GridManager.GetMovesByType(pieceState, MoveType.MOVE, recursionIndex > 1))
            {
                PieceStateSnapshot pieceStateSnapshot = new PieceStateSnapshot(pieceState);
                // Get the score for this move
                float moveScore = GetAsAdjAtkMove(pieceStateSnapshot, move, recursionIndex).movePoints;
                // Pretend we are at this location
                Vector2Int originalPos = pieceStateSnapshot.currentPos;
                GridManager.MovePiece(originalPos, move, true);
                pieceStateSnapshot.currentPos = move;
                // Calculate best move for this new virtual piece
                AdjacentAttackMove futureMove = CalculateBestMove(pieceStateSnapshot, recursionIndex + 1);
                // Stop pretending we were at that location
                GridManager.MovePiece(move, originalPos, true);
                
                // Add move points for the future
                float totalMoveScore = moveScore + futureMove.movePoints * 0.5f;
                if (totalMoveScore > futureBestMovePoints)
                {
                    futureBestMovePoints = totalMoveScore;
                    bestMove = GetAsAdjAtkMove(pieceStateSnapshot, move, recursionIndex);
                    bestMove.movePoints = totalMoveScore;
                    bestMove.numMovesThoughtAhead = recursionIndex + 1;
                }
            }
        }

        if (recursionIndex == 1)
        {
            FileWriter.Write($"<b>Final AI DECISION ({pieceState.pieceType}<{pieceState.currentPos}>):</b> [Moves thought ahead: {bestMove.numMovesThoughtAhead} ] Winner is <color=yellow>{bestMove.moveType}</color> to {bestMove.firstMove} (Final Score: {bestMove.movePoints:F1})");
        }

        return bestMove;
    }

    private AdjacentAttackMove GetAsAdjAtkMove(PieceStateSnapshot pieceState, Vector2Int move, int recIndex = 0)
    {
        List<Vector2Int> justThisMove = new List<Vector2Int>();
        justThisMove.Add(move);
        return GetBestNonAttackingMove(pieceState, justThisMove, recIndex);
    }

    private AdjacentAttackMove GetBestNonAttackingMove(PieceStateSnapshot pieceState, List<Vector2Int> nonAttackMoves, int recIndex = 0)
    {
        var (
            DIRECT_ATTACK_MOVE_POINTS_SCALER,
            ADJACENT_ATTACK_MOVE_POINTS_SCALER,
            SAFETY_SCALER,
            DEATH_PENALTY_SCALER,
            DISTANCE_SCALER) = AIBehavior.GetByPieceType(pieceState.pieceType);
        List<Piece> whitePieces = GridManager.GetPiecesByTeam(Team.White);
        //Vector2 avgPos = getAverageWhitePiecePosition(whitePieces);
        AdjacentAttackMove bestMove = null;
        float bestScore = float.MinValue;

        // Track details for the winning move to log at the end
        float winDist = 0, winSafe = 0, winDeath = 0, winNewDamageThreat = 0;
        float currentDamageThreat = CalculatePotentialDamageAt(pieceState.currentPos, whitePieces, recIndex);
        Debug.Log($"Looking at {nonAttackMoves.Count} non attacking moves at {pieceState.currentPos}");
        foreach (Vector2Int move in nonAttackMoves)
        {
            bool willDie = false;
            float currentScore = 0;
            float newDamageThreat = CalculatePotentialDamageAt(move, whitePieces, recIndex);

            // 1. DISTANCE SCORE
            float distanceScore =
                (GetMinDistanceToAnEnemy(pieceState.currentPos, whitePieces) - GetMinDistanceToAnEnemy(move, whitePieces)) * DISTANCE_SCALER;

            // 2. SAFETY PENALTY
            float potentialDamageIncrease = newDamageThreat - currentDamageThreat;
            float safety = (potentialDamageIncrease * SAFETY_SCALER);

            // 3. DEATH PENALTY
            float deathPenalty = 0.0f;
            if (newDamageThreat >= pieceState.currentHP)
            {
                willDie = true;
                deathPenalty = DEATH_PENALTY_SCALER * PieceStatsCalculator.GetPieceValue(pieceState.pieceType);
            }

            currentScore = CalculateScore(0, distanceScore, safety, deathPenalty);


            // Log individual tile considerations (Optional: comment out if console gets too crowded)
            // Debug.Log($"Tile {move}: Score {currentScore:F1} (Dist: {distanceScore:F1}, Risk: -{safetyPenalty:F1})");

            if (currentScore > bestScore)
            {
                bestScore = currentScore;
                bestMove = new AdjacentAttackMove(move, null, currentScore, willDie);
                bestMove.moveType = MoveType.MOVE;
                // Save details for the final "Decision Log"
                winDist = distanceScore;
                winSafe = safety;
                winNewDamageThreat = newDamageThreat;
                winDeath = deathPenalty;
            }
        }

        if (bestMove != null)
        {
            LogScore($"[Moves ahead: {recIndex}] {pieceState.pieceType} move to {bestMove.firstMove}", -1, 0, winDist, winSafe, winDeath, bestMove.movePoints, recIndex);
        }

        return bestMove;
    }

    private float CalculateScore(float atk, float dst, float sfty, float death, float kill = 0, float weak = 0)
    {
        return atk + dst - sfty - death + kill + weak;
    }

    private float CalculatePotentialDamageAtAfterKill(Vector2Int move, List<Piece> whitePieces, Piece targetPiece, int recursionIndex)
    {
        List<Piece> newWhitePieces = new List<Piece>(whitePieces);
        newWhitePieces.Remove(targetPiece);
        return CalculatePotentialDamageAt(move, newWhitePieces, recursionIndex);
    }

    private float CalculatePotentialDamageAt(Vector2Int move, List<Piece> whitePieces, int recursionIndex)
    {
        float potentialMaxDamageTaken = 0.0f;
        // Check if any white piece can attack or adjacent attack if piece moves here
        foreach (Piece whitePiece in whitePieces)
        {
            bool thisPieceCanAttack = false;
            List<Vector2Int> whiteAttackMoves = GridManager.GetMovesByType(whitePiece, MoveType.ANY, recursionIndex > 1);
            if (whiteAttackMoves.Contains(move))
            {
                // DIRECT ATTACK is possible
                thisPieceCanAttack = true;
            }
            if (thisPieceCanAttack)
            {
                potentialMaxDamageTaken += whitePiece.Stats.attack;
            }
        }
        return potentialMaxDamageTaken;
    }

    private float GetMinDistanceToAnEnemy(Vector2Int move, List<Piece> whitePieces)
    {
        float minDistanceToAnEnemy = float.MaxValue;
        foreach (Piece whitePiece in whitePieces)
        {
            float d = Vector2.Distance(move, whitePiece.currentPos);
            if (d < minDistanceToAnEnemy) minDistanceToAnEnemy = d;
        }

        return minDistanceToAnEnemy;
    }

    private Piece GetWeakestTarget(List<Piece> pieces)
    {
        float minHP = float.MaxValue;
        Piece weakest = null;
        foreach (Piece piece in pieces)
        {
            if (piece.Stats.currentHp < minHP)
            {
                weakest = piece;
                minHP = piece.Stats.currentHp;
            }
        }
        return weakest;
    }

    private void LogScore(string label, float targetHP, float atk, float dist, float saf, float death, float total, int recIndex = 0)
    {
        FileWriter.Write($"   [{label}] Target HP: {targetHP} | Atk Pts: +{atk} | Distance: {dist} | Safety: {saf:F1} | Death Penalty: -{death} | Thinking Moves Ahead: {recIndex} |Total: {total}");
    }
}