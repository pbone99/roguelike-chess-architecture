# Roguelike Chess Engine — Core Systems Architecture

A tactical, turn-based roguelike chess game built in **C# and Unity**. Players draft and level up persistent chess units across multi-stage encounters, combining spatial grid tactics with initiative-based turn scheduling and AI lookahead.

> **Note:** This repository showcases the core gameplay, scheduling, spatial grid, and AI systems. Art assets, shaders, prefabs, and Unity scene files are maintained in a private repository while active development continues.

![Gameplay Preview](docs/gameplay.gif)

---

## Architectural Highlights

### 1. Conditional Turn-Based (CTB) Initiative Scheduler (`CombatManager.cs`)
Instead of rigid alternating turns, unit turn order is driven by a continuous-time action-point gauge (`ACTION_THRESHOLD = 1000f`):
* Each step computes `timeRemaining = (ACTION_THRESHOLD - currentAP) / initiative` across all active units and advances global simulation time to the earliest threshold crossing.
* **`PredictTimeline(int turns)`** clones current action points onto an isolated scratchpad dictionary to project upcoming turn order for the UI without mutating live entity state.

### 2. Dual-Registry Spatial Board & AI Sandbox (`GridManager.cs`)
* Board occupancy is indexed in **$O(1)$** via `Dictionary<Vector2Int, Piece>` rather than 2D array scans or physics raycasts, separating logical grid coordinates from 3D world transforms.
* Maintains a parallel `simulatedPieceRegistry` (`Dictionary<Vector2Int, PieceStateSnapshot>`) so AI lookahead routines can execute speculative moves and captures without mutating active `MonoBehaviour` transforms or triggering scene side effects.

### 3. Utility-Based AI with Bounded Lookahead (`AIManager.cs`)
* Evaluates candidate actions using piece-archetype weighted utility functions factoring in **attack damage**, **enemy proximity delta**, **incoming threat delta**, **lethal square penalties**, and **kill/weakest-target bonuses**.
* When immediate positioning moves fall below a utility threshold, the AI performs a depth-bounded recursive search (`MovePiece` $\rightarrow$ evaluate $\rightarrow$ rollback) over `simulatedPieceRegistry` to uncover multi-step tactical setups.

### 4. Snapshot-Based Cross-Stage Persistence (`GameManager.cs`, `Piece.cs`)
* Implements the **Memento / Snapshot pattern** (`PieceSnapshot`) to decouple persistent run state (unit stats, XP, levels, surviving roster) from ephemeral scene `GameObject` instances that are destroyed and reconstructed across combat stages and shop phases.

---

## System Overview

```text
                        ┌──────────────────────┐
                        │     GameManager      │
                        │ (Stage & Turn Loop)  │
                        └──────────┬───────────┘
                                   │
         ┌─────────────────────────┼─────────────────────────┐
         ▼                         ▼                         ▼
┌─────────────────┐      ┌──────────────────┐      ┌──────────────────┐
│  CombatManager  │      │   GridManager    │      │    AIManager     │
│ (CTB Timeline & │◄────►│ (Live Board & AI │◄────►│ (Utility Scoring │
│  AP Scheduling) │      │  State Sandbox)  │      │  & Lookahead)    │
└─────────────────┘      └────────┬─────────┘      └──────────────────┘
                                  │
                                  ▼
                         ┌──────────────────┐
                         │  Piece / Snapshot│
                         │ (Entity State &  │
                         │  XP Progression) │
                         └──────────────────┘

```
## Repository Layout
```
roguelike-chess-architecture/
├── README.md
└── src/
    ├── Core/
    │   ├── GameManager.cs       # High-level stage lifecycle, turn loop, and snapshot persistence
    │   ├── GridManager.cs       # Spatial indexing, coordinate mapping, and simulated board state
    │   └── Piece.cs             # Runtime entity state, move execution, damage, and XP progression
    ├── Systems/
    │   └── CombatManager.cs     # Continuous-time action-point scheduler and timeline predictor
    └── AI/
        └── AIManager.cs         # Heuristic move evaluator and recursive board lookahead
