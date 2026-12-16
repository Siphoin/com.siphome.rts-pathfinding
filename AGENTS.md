# AGENTS.md — `com.siphome.rts-pathfinding`

## Overview
Zero-dependency Warcraft III-style navigation and crowd avoidance package for **Unity 6 (6000.0+, C# 9.0, `allowUnsafeCode: false`)**.
Core simulation runs strictly in pure C# on the XZ plane without `PhysX` (`Rigidbody` / `CharacterController`) and with **0 B GC allocations** in hot paths (`FixedUpdate`, `LateUpdate`, path queries, spatial queries).

## Module Layout
- `Runtime/Grid/` — Flat 1D `GridMap` (`IGridMap`), `CellFlags`, `GridCoord`, `ClearanceMap` (O(W*H) DP square clearance for 1x1, 2x2, KxK units), binary `GridMapSerializer` (`"SRTS"` v1), `NavigationMapAsset`.
- `Runtime/Pathfinding/` — `IndexMinHeap` (hole-sifting), `DialBucketQueue` (O(N) circular buckets for `MaxCellCost <= 36`), `AStarPathfinder` (stamp-cleared), `PathSmoother` (cost-aware Supercover DDA string pulling), `FlowField`, `FlowFieldGenerator` (single & multi-target building perimeters), `FlowFieldCache` (Zero-GC LRU pool).
- `Runtime/Avoidance/` — `CrowdAgent`, `CrowdAvoidanceSettings`, `SpatialHashGrid` (flat linked-list with exact cell filtering), `ParallelBatchRunner` (persistent background `Thread` pool — never use `ThreadPool.QueueUserWorkItem` due to Mono allocations), `CrowdSimulator`.
- `Runtime/Components/` — Prefab bridge layer: `RtsAgentComponent`, `RtsUnitProfile`, `RtsBuildingComponent`, `RtsBuildingProfile`, `RtsStaticObstacleComponent`, `RtsObstacleComponent`, `IRtsDynamicFootprint`, `RtsUnitAnimator`.
- `Runtime/RtsCrowdWorld.cs` — Composition root (`[DefaultExecutionOrder(-100)]`) managing multi-squad orders, WC3 box formations, LOS hybrid steering, centralized `FixedUpdate` obstacle sync, and centralized `LateUpdate` Transform sync.
- `Editor/` — `TerrainMapBaker`, `TerrainMapBakerWindow`, `NavigationMapAssetEditor` (2D minimap preview), `RtsCrowdWorldGizmos` (3D terrain-draped EditMode/PlayMode gizmos), `RtsPlacementGizmos`, `RtsBuildingComponentEditor`.
- `Tests/Runtime/` — 47+ NUnit PlayMode tests (requires `"testables": ["com.siphome.rts-pathfinding"]` in host project `Packages/manifest.json`).

## Architectural Invariants & Known Gotchas
1. **No External Dependencies & C# 9.0:** `Siphome.RtsPathfinding.asmdef` has `"references": []`. Do not use C# 10+ syntax (no struct field initializers or parameterless struct constructors) and do not reference `Unity.InputSystem` or `UnityEditor` inside `Runtime/`.
2. **Lifecycle Execution Order:** `RtsCrowdWorld` uses `[DefaultExecutionOrder(-100)]`, and `RtsAgentComponent` / `RtsBuildingComponent` / `RtsObstacleComponent` include a `Start()` fallback in case `OnEnable()` runs before `RtsCrowdWorld.Awake()`.
3. **Unit Scale Rule:** `CollisionRadius <= (FootprintSize * CellSize) * 0.5f`. On `CellSize = 0.5m`: `1x1` Footman uses `r <= 0.23m`, `2x2` Knight uses `r <= 0.45m`. Violating this causes A* paths to hug walls closer than the agent's physical radius.
4. **Buildings vs Static Obstacles:**
   - `RtsStaticObstacleComponent` is baked into `NavigationMapAsset` as `BlockedTerrain` (non-attackable, zero runtime overhead).
   - `RtsBuildingComponent` is skipped by `TerrainMapBaker` and lives dynamically on `BlockedStructure` via ref-counting; attackable via `OrderApproachBuilding` / `OrderApproachFootprint`.
5. **Cross-Squad Isolation:** `CrowdAgent.OrderGroupId` scopes `IsBlockedBySettledNeighbor` arrival propagation so moving Squad B never falsely stops behind parked Squad A.
6. **Zero-GC Spatial Queries:** Gameplay combat/aggro/build checks use `CrowdSimulator.QueryAgentsInRadius`, `QueryTouchingAgents`, `QueryAgentsInAabbRange`, `IsAgentInAabbRange`, `IsAgentTouchingBlockedCell`, and `RtsCrowdWorld.CanPlaceBuilding(..., checkOccupyingAgents: true)` with caller-owned `Span<int>`.
7. **Unity Object Equality:** Never use `?.` or `??` on `UnityEngine.Object` subclasses. Use `Shader.PropertyToID` and `Animator.StringToHash`.

## API Reference
See `docs/API_REFERENCE.md` (regenerate via `.\Generate-ApiDocs.ps1` after changing public signatures).