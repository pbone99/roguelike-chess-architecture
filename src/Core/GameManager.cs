using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Orchestrates the high-level roguelike game loop across deployment, turn-based combat,
/// and inter-stage progression using immutable PieceSnapshots to persist roster state.
/// </summary>
public class GameManager : MonoBehaviour
{
    public TurnDisplayUI turnDisplayUI;
    public static GameManager Instance;
    public Piece currentTurnPiece;
    public bool combatMode = false;
    public List<Piece> turnQueue;
    public List<PieceSnapshot> startingPieceSnapshots;
    private List<PieceSnapshot> survivingPieceSnapshots;
    private Piece king;

    [Header("Campaign Setup")]
    public Campaign campaign;
    public int stageNumber = 0;
    private int stageXpValue;
    private int stageGoldValue;
    
    public static event Action OnCombatEnd;
    public static event Action OnCombatStart;


    void Awake() => Instance = this;

    private void Start()
    {
        InitializeKing();
        StartNewStage(Constants.GetFirstRoundWhiteTeam());
    }

    public void BeginCombatPhase()
    {
        OnCombatStart?.Invoke();
        Debug.Log($"Starting combat phase with {startingPieceSnapshots.Count} white pieces");
        combatMode = true;
        // Starts a "Background Process" to sort once everything is loaded
        StartCoroutine(InitializeCombat());
    }

    public void StartNewStage(List<PieceSnapshot> teamSnapshots)
    {
        teamSnapshots.Sort(Constants.ByPieceValue);
        EncounterManager.Instance.GenerateEnemyTeam(stageNumber, campaign.GetEncounter(stageNumber));

        startingPieceSnapshots?.Clear();
        PlaceKing();
        DeploymentManager.Instance.BeginDeployment(teamSnapshots, survivingPieceSnapshots);
    }

    private void InitializeKing()
    {
        GameObject kingObject = Instantiate(DeploymentManager.Instance.pieceDatabase.Get3DPrefabForPiece(PieceType.King));
        king = kingObject.GetComponent<Piece>();
        king.SetupFromSnapshot(Constants.GeneratePieceSnapshot(PieceType.King), null);
    }

    private void PlaceKing()
    {
        king.transform.position = GridManager.GridPosToWorldPos(Constants.KING_STARTING_POS);
        king.currentPos = Constants.KING_STARTING_POS;
        king.startPos = Constants.KING_STARTING_POS;
        RegisterPiece(king);
    }

    int GetStageValue()
    {
        int value = 0;
        GridManager.GetPiecesByTeam(Team.Black).ForEach((piece => value += PieceStatsCalculator.GetPieceValue(piece.pieceType)));
        Debug.Log($"Stage value: {value}");
        return value;
    }

    public Piece GetCurrentPiece()
    {
        return currentTurnPiece;
    }

    public void RemovePieceFromQueue(Piece piece)
    {
        turnQueue.RemoveAll((p) => p == piece);
    }

    public void CheckRoundOver()
    {
        List<Piece> blackPieces = GridManager.GetPiecesByTeam(Team.Black);
        if (blackPieces.Count == 0)
        {
            // Win
            WinRound();
        }
        List<Piece> whitePieces = turnQueue.FindAll(p => p.team == Team.White);
        if (whitePieces.Count == 0)
        {
            // Lose
            // TODO: Handle defeat state (King captured or roster wiped)
        }
    }

    private void WinRound()
    {
        EndTurn(true);
        List<Piece> remainingPieces = GridManager.GetPiecesByTeam(Team.White);
        combatMode = false;
        GridManager.Clear();
        OnCombatEnd?.Invoke();
        turnQueue.Clear();
        stageNumber++;
        survivingPieceSnapshots = new List<PieceSnapshot>();
        foreach (Piece piece in remainingPieces)
        {
            piece.Stats = PieceStatsCalculator.GetStatsForPiece(piece.pieceType, piece.Stats.level, piece.Stats.xp + stageXpValue, piece.Stats.currentHp);
            PieceSnapshot endSnapshot = new PieceSnapshot(piece);
            survivingPieceSnapshots.Add(endSnapshot);
            // We will recreate this next stage using the snapshot we just took
            if (piece.pieceType != PieceType.King)
            {
                Destroy(piece.gameObject);
            }
            Debug.Log($"Adding snapshot for {endSnapshot.ToString()}");
        }
        MainUI.Instance.ShowVictoryScreen(startingPieceSnapshots, survivingPieceSnapshots, stageGoldValue);
    }

    IEnumerator InitializeCombat() {
        // yield return null waits exactly ONE frame.
        // By the second frame, every Piece's Start() has finished.
        yield return null; 
        turnQueue = CombatManager.Instance.PredictTimeline(5);
        stageXpValue = GetStageValue();
        stageGoldValue = Constants.BASE_STAGE_GOLD + stageXpValue * Constants.STAGE_GOLD_MULTIPLIER;
        StartTurn();
    }

    public void EndPlayerTurn()
    {
        if (currentTurnPiece.team == Team.White)
        {
            EndTurn();
        }
    }

    public void StartTurn()
    {
        if (turnQueue.Count < 5)
        {
            turnQueue = CombatManager.Instance.PredictTimeline(5);
        }
        currentTurnPiece = CombatManager.Instance.GetNextActingPiece();
        turnDisplayUI.UpdateUI(currentTurnPiece.team);
        GridHighlightManager.Instance.DisplayCurrentTurnHighlight();
        TurnQueueUI.Instance.UpdateQueue();
        if (GridManager.GetMovesByType(currentTurnPiece).Count == 0)
        {
            currentTurnPiece.ShowPopup("PASS", Color.gray6);
            StartCoroutine(WaitAndEndTurn(1));
            return;
        }
        if (currentTurnPiece.team == Team.Black)
        {
            if (AIManager.Instance != null)
            {
                StartCoroutine(AIManager.Instance.ExecuteAITurn(currentTurnPiece));
            }
            else
            {
                Debug.LogError("AIManager Instance is NULL!");
            }
        }
    }

    public IEnumerator WaitAndEndTurn(float seconds)
    {
        yield return new WaitForSeconds(seconds);
        EndTurn();
    }
    
    public void EndTurn(bool finalTurn = false)
    {
        GridHighlightManager.Instance.ClearHighlights();
        PlayerController.Instance.DeselectPiece();
        if (turnQueue != null && turnQueue.Count > 0)
        {
            turnQueue.RemoveAt(0);
        }
        if (!finalTurn)
        {
            StartTurn();
        }
    }

    public void RegisterPiece(Piece piece)
    {
        if (piece.team == Team.White)
        {
            if (startingPieceSnapshots == null)
            {
                startingPieceSnapshots = new List<PieceSnapshot>();
            }
            startingPieceSnapshots.Add(new PieceSnapshot(piece));
        }
        GridManager.RegisterPiece(piece);
    }
}
