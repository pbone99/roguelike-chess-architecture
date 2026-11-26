using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Resolves turn order using a Conditional Turn-Based (CTB) action-point gauge,
/// advancing simulation time continuously until the next unit reaches the action threshold.
/// </summary>
public class CombatManager : MonoBehaviour
{
    public static CombatManager Instance;
    private const float ACTION_THRESHOLD = 1000f;

    private void Awake() => Instance = this;

    public Piece GetNextActingPiece()
    {
        List<Piece> allPieces = GridManager.GetAllPieces();
        
        if (allPieces.Count == 0) return null;

        Piece nextPiece = null;
        float shortestTime = float.MaxValue;

        foreach (Piece piece in allPieces)
        {
            float timeRemaining = GetTimeRemaining(piece.currentActionPoints, piece.GetInitiative());
            if (timeRemaining < shortestTime)
            {
                shortestTime = timeRemaining;
                nextPiece = piece;
            }
        }
        foreach (Piece piece in allPieces)
        {
            piece.currentActionPoints += (shortestTime * piece.GetInitiative());
        }
        if (nextPiece is null) return null;
        nextPiece.currentActionPoints -= ACTION_THRESHOLD;
        return nextPiece;
    }

    public List<Piece> PredictTimeline(int turnsToPredict)
    {
        List<Piece> allPieces = GridManager.GetAllPieces();
        List<Piece> timeline = new List<Piece>();

        if (allPieces.Count == 0) return timeline;

        // 1. Create a temporary scratchpad of everyone's current Action Points
        Dictionary<Piece, float> simulatedAP = new Dictionary<Piece, float>();
        foreach (Piece piece in allPieces)
        {
            simulatedAP[piece] = piece.currentActionPoints;
        }

        // 2. Run the math in a vacuum X times
        for (int i = 0; i < turnsToPredict; i++)
        {
            Piece nextPiece = null;
            float shortestTime = float.MaxValue;

            // Predict who wins this round
            foreach (Piece piece in allPieces)
            {
                float timeToTurn = GetTimeRemaining(simulatedAP[piece], piece.GetInitiative());
                
                if (timeToTurn < shortestTime)
                {
                    shortestTime = timeToTurn;
                    nextPiece = piece;
                }
            }

            // Fast-forward the simulated scratchpad time
            foreach (Piece piece in allPieces)
            {
                simulatedAP[piece] += (shortestTime * piece.GetInitiative());
            }
            if (nextPiece is null) return timeline;
            // The winner spends their simulated points
            simulatedAP[nextPiece] -= ACTION_THRESHOLD;

            // Add the winner's reference to our UI timeline
            timeline.Add(nextPiece);
        }

        return timeline;
    }

    private float GetTimeRemaining(float currentActionPoints, int initiative)
    {
        if (initiative <= 0) return float.MaxValue;
        return (ACTION_THRESHOLD - currentActionPoints) / initiative;
    }
    
}