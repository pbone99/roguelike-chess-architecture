using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Manages spatial board state, grid-to-world coordinate conversions, and move validation
/// across both the live board and an isolated snapshot registry for AI lookahead simulations.
/// </summary>
public static class GridManager
{
    private static float squareSize = 2.5f;
    private static Dictionary<Vector2Int, Piece> pieceRegistry = new Dictionary<Vector2Int, Piece>();
    // For AI predictions
    private static Dictionary<Vector2Int, PieceStateSnapshot> simulatedPieceRegistry = new Dictionary<Vector2Int, PieceStateSnapshot>();

    public static void Clear()
    {
        pieceRegistry.Clear();
    }
    public static Vector3 GridPosToWorldPos(Vector2 pos, float currentY = 0.5f)
    {
        return new Vector3((-pos.y) * squareSize, currentY, (pos.x) * squareSize);
    }

    public static Vector2Int WorldPosToGridPos(Vector3 pos)
    {
        int x = Mathf.RoundToInt( pos.z / squareSize);
        int y = Mathf.RoundToInt(-pos.x / squareSize);
        return new Vector2Int(x, y);
    }

    public static void RegisterPiece(Piece piece)
    {
        // If something was already there, remove it first
        if (pieceRegistry.ContainsKey(piece.startPos)) 
            pieceRegistry.Remove(piece.startPos);

        pieceRegistry.Add(piece.startPos, piece);
        FileWriter.Write($"Registered {piece.name} at {piece.startPos}");
        Debug.Log($"Registered {piece.name} at {piece.startPos}");
    }

    public static void MovePiece(Vector2Int oldPos, Vector2Int newPos, bool isSimulated = false)
    {
        if (isSimulated)
        {
            Debug.Log($"Simulating movement from {oldPos} to {newPos}");
            PieceStateSnapshot pieceSnapshot = simulatedPieceRegistry[oldPos];
            simulatedPieceRegistry.Remove(oldPos);
            // Update the snapshot
            pieceSnapshot.currentPos = newPos;
            // Simulated kill
            if (simulatedPieceRegistry.ContainsKey(newPos))
            {
                simulatedPieceRegistry.Remove(newPos);
            }
            simulatedPieceRegistry.Add(newPos, pieceSnapshot);
            return;
        }
        Piece piece = pieceRegistry[oldPos];
        pieceRegistry.Remove(oldPos);
        // Piece at new pos killed
        if (pieceRegistry.ContainsKey(newPos))
        {
            GameManager.Instance.RemovePieceFromQueue(pieceRegistry[newPos]);
            pieceRegistry.Remove(newPos);
        }
        pieceRegistry.Add(newPos, piece);
    }

    public static void UpdateSimulatedPieceRegistry()
    {
        simulatedPieceRegistry.Clear();
        foreach (KeyValuePair<Vector2Int, Piece> pair in pieceRegistry)
        {
            simulatedPieceRegistry.Add(pair.Key, new PieceStateSnapshot(pair.Value));
        }
    }

    public static Piece GetPieceAt(Vector2Int pos)
    {
        if (pieceRegistry.ContainsKey(pos))
        {
            return pieceRegistry[pos];
        }
        return null;
    }

    public static List<Piece> GetPiecesAt(List<Vector2Int> poses)
    {
        List<Piece> pieces = new List<Piece>();
        foreach (Vector2Int pos in poses)
        {
            if (pieceRegistry.ContainsKey(pos))
            {
                pieces.Add(pieceRegistry[pos]);
            }
        }
        return pieces;
    }

    public static float GetSquareSize()
    {
        return squareSize;
    }

    public static Dictionary<Vector2Int, MoveType> GetPossibleMoves(PieceStateSnapshot pieceState, bool isSimulated = false)
    {
        Dictionary<Vector2Int, MoveType> possibleMoves = new Dictionary<Vector2Int, MoveType>();
        
        if (isSimulated)
        {
            return GetPossibleSimulatedMoves(pieceState);
        }
        foreach (Vector2Int move in MovesCalculator.GetMovesForPiece(pieceState, new List<Piece>(pieceRegistry.Values)))
        {
            if (pieceRegistry.ContainsKey(move))
            {
                Piece targetPiece = pieceRegistry[move];
                if (targetPiece.team != pieceState.team)
                {
                    possibleMoves.Add(move, MoveType.ATTACK);
                }
            }
            else
            {
                possibleMoves.Add(move, MoveType.MOVE);
            }
        }

        // Some pieces can attack outside of their move range (e.g. Pawns)
        foreach (Vector2Int attack in MovesCalculator.GetAttacksForPiece(pieceState, new List<Piece>(pieceRegistry.Values)))
        {
            if (pieceRegistry.ContainsKey(attack) && !possibleMoves.ContainsKey(attack))
            {
                Piece targetPiece = pieceRegistry[attack];
                if (targetPiece.team != pieceState.team)
                {
                    possibleMoves.Add(attack, MoveType.ATTACK);
                }
            }
        }
        return possibleMoves;
    }

    public static Dictionary<Vector2Int, MoveType> GetPossibleSimulatedMoves(PieceStateSnapshot pieceState)
    {
        Dictionary<Vector2Int, MoveType> possibleMoves = new Dictionary<Vector2Int, MoveType>();
        foreach (Vector2Int move in MovesCalculator.GetMovesForPiece(pieceState, new List<PieceStateSnapshot>(simulatedPieceRegistry.Values)))
        {
            if (simulatedPieceRegistry.TryGetValue(move, out PieceStateSnapshot targetPiece))
            {
                if (targetPiece.team != pieceState.team)
                {
                    possibleMoves.Add(move, MoveType.ATTACK);
                }
            }
            else
            {
                possibleMoves.Add(move, MoveType.MOVE);
            }
        }
        foreach (Vector2Int attack in MovesCalculator.GetAttacksForPiece(pieceState, new List<PieceStateSnapshot>(simulatedPieceRegistry.Values)))
        {
            if (simulatedPieceRegistry.ContainsKey(attack) && !possibleMoves.ContainsKey(attack))
            {
                PieceStateSnapshot targetPiece = simulatedPieceRegistry[attack];
                if (targetPiece.team != pieceState.team)
                {
                    possibleMoves.Add(attack, MoveType.ATTACK);
                }
            }
        }

        return possibleMoves;
    }

    public static Dictionary<Vector2Int, MoveType> GetPossibleMoves(Piece piece)
    {
        return GetPossibleMoves(new PieceStateSnapshot(piece));
    }

    public static List<Vector2Int> GetAdjacentAttackMoves(Piece piece)
    {
        List<Vector2Int> moves = new List<Vector2Int>();
        foreach (Vector2Int move in GetMovesByType(piece, MoveType.MOVE))
        {
            foreach (Piece enemy in GetAdjacentEnemies(move, piece.team))
            {
                moves.Add(enemy.currentPos);
            }
        }
        return moves;
    }

    public static List<Vector2Int> GetMovesByType(PieceStateSnapshot pieceState, MoveType moveType, bool isSimulated = false)
    {
        List<Vector2Int> moves = new List<Vector2Int>();
        foreach (var element in GetPossibleMoves(pieceState, isSimulated))
        {
            if (element.Value == moveType || moveType == MoveType.ANY)
            {
                moves.Add(element.Key);
            }
        }
        return moves;
    }

    public static List<Vector2Int> GetMovesByType(Piece piece, MoveType moveType = MoveType.ANY, bool isSimulated = false)
    {
        return GetMovesByType(new PieceStateSnapshot(piece), moveType, isSimulated);
    }
    
    public static List<Piece> GetAdjacentEnemies(Vector2Int targetPos, Team friendlyTeam)
    {
        List<Piece> enemies = new List<Piece>();
        foreach (Vector2Int pos in GetAdjacentTiles(targetPos))
        {
            Piece p = GetPieceAt(pos);
            if (p != null && p.team != friendlyTeam)
            {
                enemies.Add(p);
            }
        }
        return enemies;
    }

    public static List<Vector2Int> GetAdjacentTiles(Vector2Int pos)
    {
        List<Vector2Int> adjacentTiles = new List<Vector2Int>();
        Vector2Int[] neighbors = {
            Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right,
        };
        foreach (var offset in neighbors)
        {
            adjacentTiles.Add(pos + offset);
        }

        return adjacentTiles;
    }

    public static List<Piece> GetPiecesByTeam(Team team)
    {
        List<Piece> pieces = new List<Piece>();
        foreach (Piece piece in pieceRegistry.Values)
        {
            if (piece.team == team)
            {
                pieces.Add(piece);
            }
        }
        return pieces;
    }

    public static List<Piece> GetAllPieces()
    {
        return new List<Piece>(pieceRegistry.Values);
    }
    
    public static List<PieceStateSnapshot> GetAllSimulatedPieces()
    {
        return new List<PieceStateSnapshot>(simulatedPieceRegistry.Values);
    }
}