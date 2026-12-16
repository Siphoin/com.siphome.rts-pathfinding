# API Reference — `com.siphome.rts-pathfinding`

_Auto-generated from C# signatures and XML documentation comments in `Runtime/`._

## Table of Contents

- [`Siphome.RtsPathfinding`](#siphomertspathfinding)
  - [`public sealed class RtsCrowdWorld`](#public-sealed-class-rtscrowdworld)
- [`Siphome.RtsPathfinding.Avoidance`](#siphomertspathfindingavoidance)
  - [`public struct CrowdAgent`](#public-struct-crowdagent)
  - [`public sealed class CrowdAvoidanceSettings`](#public-sealed-class-crowdavoidancesettings)
  - [`public sealed class CrowdSimulator`](#public-sealed-class-crowdsimulator)
- [`Siphome.RtsPathfinding.Components`](#siphomertspathfindingcomponents)
  - [`public sealed class RtsAgentComponent`](#public-sealed-class-rtsagentcomponent)
  - [`public sealed class RtsBuildingComponent`](#public-sealed-class-rtsbuildingcomponent)
  - [`public sealed class RtsBuildingProfile`](#public-sealed-class-rtsbuildingprofile)
  - [`public sealed class RtsObstacleComponent`](#public-sealed-class-rtsobstaclecomponent)
  - [`public sealed class RtsStaticObstacleComponent`](#public-sealed-class-rtsstaticobstaclecomponent)
  - [`public sealed class RtsUnitAnimator`](#public-sealed-class-rtsunitanimator)
  - [`public sealed class RtsUnitProfile`](#public-sealed-class-rtsunitprofile)
- [`Siphome.RtsPathfinding.Grid`](#siphomertspathfindinggrid)
  - [`public enum CellFlags`](#public-enum-cellflags)
  - [`public sealed class ClearanceMap`](#public-sealed-class-clearancemap)
  - [`public readonly struct GridCoord`](#public-readonly-struct-gridcoord)
  - [`public sealed class GridMap`](#public-sealed-class-gridmap)
  - [`public static class GridMapSerializer`](#public-static-class-gridmapserializer)
  - [`public interface IGridMap`](#public-interface-igridmap)
  - [`public sealed class NavigationMapAsset`](#public-sealed-class-navigationmapasset)
- [`Siphome.RtsPathfinding.Pathfinding`](#siphomertspathfindingpathfinding)
  - [`public sealed class AStarPathfinder`](#public-sealed-class-astarpathfinder)
  - [`public sealed class FlowField`](#public-sealed-class-flowfield)
  - [`public sealed class FlowFieldCache`](#public-sealed-class-flowfieldcache)
  - [`public sealed class FlowFieldGenerator`](#public-sealed-class-flowfieldgenerator)
  - [`public sealed class IndexMinHeap`](#public-sealed-class-indexminheap)
  - [`public static class PathSmoother`](#public-static-class-pathsmoother)

---

## Siphome.RtsPathfinding

_Defined in `Runtime/RtsCrowdWorld.cs`_

### `public sealed class RtsCrowdWorld`

- **Inherits / Implements:** `MonoBehaviour`

- **Attributes:** `[DefaultExecutionOrder(-100)]`

MonoBehaviour simulation host bridging `GridMap`, `ClearanceMap`,
`FlowFieldCache`, `CrowdSimulator`, and prefab bridge components
with WC3-style rank-and-file formations, line-of-sight hybrid steering, multi-squad orders, and building approach.

**Properties**

#### `public static RtsCrowdWorld Current { get; }` _(Property)_

Gets the currently active `RtsCrowdWorld` instance for prefabs spawned without explicit injection.

- **Type:** `RtsCrowdWorld`

#### `public IGridMap Grid { get; }` _(Property)_

Gets the underlying navigation grid.

- **Type:** `IGridMap`

#### `public NavigationMapAsset BakedMap { get; }` _(Property)_

Gets the optional baked navigation map asset assigned to this world.

- **Type:** `NavigationMapAsset`

#### `public ClearanceMap Clearance { get; }` _(Property)_

Gets the cached clearance map for multi-cell footprints.

- **Type:** `ClearanceMap`

#### `public FlowFieldCache FlowFieldCache { get; }` _(Property)_

Gets the pooled LRU flow field cache shared across all squads.

- **Type:** `FlowFieldCache`

#### `public CrowdSimulator Simulator { get; }` _(Property)_

Gets the active crowd simulator.

- **Type:** `CrowdSimulator`

#### `public FlowField CurrentFlowField { get; }` _(Property)_

Gets the most recently issued flow field (used for gizmo/telemetry inspection).

- **Type:** `FlowField`

#### `public bool HasActiveTarget { get; }` _(Property)_

Gets a value indicating whether at least one flow field order has been issued.

- **Type:** `bool`

#### `public GridCoord CurrentTarget { get; }` _(Property)_

Gets the anchor coordinate of the most recently issued order.

- **Type:** `GridCoord`

#### `public int UnitFootprintSize { get; }` _(Property)_

Gets the default discrete square footprint size in cells.

- **Type:** `int`

#### `public float AgentStopRadius { get; }` _(Property)_

Gets the stop radius around a formation slot where agents settle.

- **Type:** `float`

#### `public int SurroundTargetAgentId { get; }` _(Property)_

Gets the identifier of the most recently targeted surround agent, or -1 if none.

- **Type:** `int`

**Methods**

#### `public void EnsureInitialized()` _(Method)_

Ensures internal pure C# simulation subsystems are constructed.

#### `public bool CanPlaceBuilding(GridCoord minCell, int sizeX, int sizeY)` _(Method)_

Checks whether a building footprint of `sizeX` by `sizeY` cells
fits inside grid bounds with every cell currently walkable.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `minCell` | `GridCoord` | - | Bottom-left grid coordinate. |
| `sizeX` | `int` | - | Building width in cells. |
| `sizeY` | `int` | - | Building height in cells. |

- **Returns:** `bool` — True if placement is valid; otherwise false.

#### `public bool CanPlaceBuilding(GridCoord minCell, int sizeX, int sizeY, bool checkOccupyingAgents, int ignoreAgentId = -1)` _(Method)_

Checks whether a building footprint fits on walkable cells and optionally verifies no agents occupy the site.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `minCell` | `GridCoord` | - | Bottom-left grid coordinate. |
| `sizeX` | `int` | - | Building width in cells. |
| `sizeY` | `int` | - | Building height in cells. |
| `checkOccupyingAgents` | `bool` | - | If true, rejects placement when any agent overlaps the footprint. |
| `ignoreAgentId` | `int` | `-1` | Optional agent ID allowed on the site (e.g. the builder). |

- **Returns:** `bool` — True if the site is clear for placement; otherwise false.

#### `public bool OrderApproachFootprint(int agentId, GridCoord minCell, int sizeX, int sizeY, float approachRange = 0.35f)` _(Method)_

Orders a single agent to approach a rectangular grid footprint (including an unbuilt blueprint site)
within `approachRange` of its outer edge.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `agentId` | `int` | - | Builder or attacker agent identifier. |
| `minCell` | `GridCoord` | - | Bottom-left grid coordinate of the site. |
| `sizeX` | `int` | - | Site width in cells. |
| `sizeY` | `int` | - | Site height in cells. |
| `approachRange` | `float` | `0.35f` | Desired stop distance outside the site's perimeter. |

- **Returns:** `bool` — True if a valid approach order was assigned.

#### `public int SpawnAgent(Vector3 worldPosition, float radius, float maxSpeed, bool isKinematic = false, int footprintSize = 0)` _(Method)_

Registers a new crowd agent at the given world position with an optional discrete footprint size.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `worldPosition` | `Vector3` | - | Initial world-space position. |
| `radius` | `float` | - | Collision radius. |
| `maxSpeed` | `float` | - | Maximum planar speed. |
| `isKinematic` | `bool` | `false` | True if immovable by neighbors (e.g. target Hero). |
| `footprintSize` | `int` | `0` | Discrete footprint in cells (0 uses `RtsCrowdWorld` default). |

- **Returns:** `int` — Stable agent identifier.

#### `public bool RemoveAgent(int agentId)` _(Method)_

Removes an agent from the simulation and clears its order state.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `agentId` | `int` | - | Agent identifier returned by `SpawnAgent`. |

- **Returns:** `bool` — True if removed; otherwise false.

#### `public bool OrderMove(int agentId, Vector3 worldPosition)` _(Method)_

Orders a single agent to move to `worldPosition` using its own discrete footprint.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `agentId` | `int` | - | Agent identifier. |
| `worldPosition` | `Vector3` | - | Destination in world space. |

- **Returns:** `bool` — True if a valid path order was assigned.

#### `public bool OrderMove(ReadOnlySpan<int> agentIds, Vector3 worldPosition)` _(Method)_

Orders a squad of agents to move in a WC3-style rank-and-file box formation to `worldPosition`,
preserving relative unit positions and aligning uniform facing on arrival.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `agentIds` | `ReadOnlySpan<int>` | - | Agent identifiers belonging to this squad order. |
| `worldPosition` | `Vector3` | - | Destination center in world space. |

- **Returns:** `bool` — True if at least one agent received a valid move order.

#### `public bool OrderSurround(int agentId, int targetAgentId)` _(Method)_

Orders a single agent to surround `targetAgentId` in a 360-degree melee ring.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `agentId` | `int` | - | Attacker agent identifier. |
| `targetAgentId` | `int` | - | Target agent identifier. |

- **Returns:** `bool` — True if surround steering started.

#### `public bool OrderSurround(ReadOnlySpan<int> agentIds, int targetAgentId)` _(Method)_

Orders a squad of agents to surround `targetAgentId` in a 360-degree melee ring.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `agentIds` | `ReadOnlySpan<int>` | - | Squad agent identifiers. |
| `targetAgentId` | `int` | - | Target agent identifier. |

- **Returns:** `bool` — True if at least one agent received a valid surround order.

#### `public bool OrderApproachBuilding(int agentId, RtsBuildingComponent building, float attackRange = 0.35f)` _(Method)_

Orders a single agent to approach an attackable `RtsBuildingComponent` within `attackRange`.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `agentId` | `int` | - | Attacker agent identifier. |
| `building` | `RtsBuildingComponent` | - | Target building component. |
| `attackRange` | `float` | `0.35f` | Attack distance from the building's outer wall. |

- **Returns:** `bool` — True if the building is targetable and a valid approach order was assigned.

#### `public bool OrderApproachBuilding(ReadOnlySpan<int> agentIds, RtsBuildingComponent building, float attackRange = 0.35f)` _(Method)_

Orders a squad to approach and surround an attackable `RtsBuildingComponent` within `attackRange`.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `agentIds` | `ReadOnlySpan<int>` | - | Squad agent identifiers. |
| `building` | `RtsBuildingComponent` | - | Target building component. |
| `attackRange` | `float` | `0.35f` | Attack distance from the building's outer wall. |

- **Returns:** `bool` — True if the building is targetable and at least one agent received the order.

#### `public bool OrderApproachObstacle(int agentId, RtsObstacleComponent obstacle, float attackRange = 0.35f)` _(Method)_

Orders a single agent to approach an `RtsObstacleComponent` within `attackRange`.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `agentId` | `int` | - | Attacker agent identifier. |
| `obstacle` | `RtsObstacleComponent` | - | Target obstacle component. |
| `attackRange` | `float` | `0.35f` | Attack distance from the outer wall. |

- **Returns:** `bool` — True if a valid approach order was assigned.

#### `public bool OrderApproachObstacle(ReadOnlySpan<int> agentIds, RtsObstacleComponent obstacle, float attackRange = 0.35f)` _(Method)_

Orders a squad to approach an `RtsObstacleComponent` within `attackRange`.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `agentIds` | `ReadOnlySpan<int>` | - | Squad agent identifiers. |
| `obstacle` | `RtsObstacleComponent` | - | Target obstacle component. |
| `attackRange` | `float` | `0.35f` | Attack distance from the outer wall. |

- **Returns:** `bool` — True if at least one agent received a valid approach order.

#### `public bool OrderApproachFootprint(ReadOnlySpan<int> agentIds, GridCoord minCell, int sizeX, int sizeY, float attackRange = 0.35f)` _(Method)_

Orders a squad to approach a rectangular blocked footprint on any accessible side within `attackRange`.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `agentIds` | `ReadOnlySpan<int>` | - | Squad agent identifiers. |
| `minCell` | `GridCoord` | - | Bottom-left grid coordinate of the target structure. |
| `sizeX` | `int` | - | Structure width in cells. |
| `sizeY` | `int` | - | Structure height in cells. |
| `attackRange` | `float` | `0.35f` | Desired stop distance from the structure's world AABB. |

- **Returns:** `bool` — True if at least one agent received a valid approach order.

#### `public void OrderStop(int agentId)` _(Method)_

Stops a single agent and clears its active order.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `agentId` | `int` | - | Agent identifier. |

#### `public void OrderStop(ReadOnlySpan<int> agentIds)` _(Method)_

Stops all specified agents and clears their active orders.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `agentIds` | `ReadOnlySpan<int>` | - | Agent identifiers to stop. |

#### `public bool SetMoveTarget(Vector3 worldPosition)` _(Method)_

Convenience method commanding all non-kinematic agents to move to `worldPosition` in formation.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `worldPosition` | `Vector3` | - | Desired world-space destination. |

- **Returns:** `bool` — True if at least one agent received a valid move order.

#### `public bool SetSurroundTarget(int targetAgentId)` _(Method)_

Convenience method commanding all non-kinematic agents to surround `targetAgentId`.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `targetAgentId` | `int` | - | Target agent identifier. |

- **Returns:** `bool` — True if surround navigation started.

#### `public void SetStructureFootprint(int minX, int minY, int sizeX, int sizeY, bool occupy)` _(Method)_

Places or removes a rectangular dynamic structure footprint on the navigation grid.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `minX` | `int` | - | Minimum grid X index. |
| `minY` | `int` | - | Minimum grid Y index. |
| `sizeX` | `int` | - | Footprint width in cells. |
| `sizeY` | `int` | - | Footprint height in cells. |
| `occupy` | `bool` | - | True to occupy; false to clear. |

#### `public int QueryAgentsInRadius(Vector3 worldCenter, float radius, Span<int> results, int excludeAgentId = -1)` _(Method)_

Queries all active agents within `radius` of a world-space point (XZ plane) without allocations.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `worldCenter` | `Vector3` | - | World-space query center. |
| `radius` | `float` | - | Query radius. |
| `results` | `Span<int>` | - | Caller-owned buffer receiving agent IDs. |
| `excludeAgentId` | `int` | `-1` | Optional agent ID to exclude (-1 for none). |

- **Returns:** `int` — Number of matching agent IDs written into `results`.

#### `public bool TryGetClosestAgent(Vector3 worldCenter, float maxRadius, out int closestAgentId, out float edgeDistance, int excludeAgentId = -1)` _(Method)_

Finds the closest active agent to a world-space point (XZ plane).

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `worldCenter` | `Vector3` | - | World-space query center. |
| `maxRadius` | `float` | - | Maximum search radius. |
| `closestAgentId` | `out int` | - | Found agent ID, or -1 if none. |
| `edgeDistance` | `out float` | - | Gap to the agent's collision edge. |
| `excludeAgentId` | `int` | `-1` | Optional agent ID to exclude (-1 for none). |

- **Returns:** `bool` — True if an agent was found; otherwise false.

#### `public bool IsAgentTouchingObstacle(int agentId, out GridCoord hitCell, float tolerance = 0.05f)` _(Method)_

Checks whether `agentId` is contacting any blocked terrain, building, or map boundary cell.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `agentId` | `int` | - | Agent identifier. |
| `hitCell` | `out GridCoord` | - | Nearest contacting blocked cell coordinate. |
| `tolerance` | `float` | `0.05f` | Extra contact margin beyond the agent's radius. |

- **Returns:** `bool` — True if touching a blocked cell; otherwise false.

#### `public bool IsAgentInBuildingRange(int agentId, RtsBuildingComponent building, float maxEdgeDistance)` _(Method)_

Checks whether `agentId` is within `maxEdgeDistance` of `building`'s outer wall.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `agentId` | `int` | - | Agent identifier. |
| `building` | `RtsBuildingComponent` | - | Target building component. |
| `maxEdgeDistance` | `float` | - | Allowed gap from agent edge to building wall (e.g. 0.35m melee, 5m ranged). |

- **Returns:** `bool` — True if within range; otherwise false.

#### `public bool IsAgentInFootprintRange(int agentId, GridCoord minCell, int sizeX, int sizeY, float maxEdgeDistance)` _(Method)_

Checks whether `agentId` is within `maxEdgeDistance` of a rectangular grid footprint.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `agentId` | `int` | - | Agent identifier. |
| `minCell` | `GridCoord` | - | Bottom-left footprint coordinate. |
| `sizeX` | `int` | - | Footprint width in cells. |
| `sizeY` | `int` | - | Footprint height in cells. |
| `maxEdgeDistance` | `float` | - | Allowed gap from agent edge to footprint edge. |

- **Returns:** `bool` — True if within range; otherwise false.

#### `public float GetDistanceToBuildingEdge(int agentId, RtsBuildingComponent building)` _(Method)_

Returns the edge-to-wall distance from `agentId` to `building`.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `agentId` | `int` | - | Agent identifier. |
| `building` | `RtsBuildingComponent` | - | Target building component. |

- **Returns:** `float` — Distance in world units (0 or negative if touching).

#### `public int QueryAgentsNearBuilding(RtsBuildingComponent building, float range, Span<int> results)` _(Method)_

Queries all agents within `range` of `building`'s outer walls (e.g. tower aggro or aura).

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `building` | `RtsBuildingComponent` | - | Target building component. |
| `range` | `float` | - | Range outside the building walls. |
| `results` | `Span<int>` | - | Caller-owned span populated with matching agent IDs. |

- **Returns:** `int` — Number of agent IDs written into `results`.

#### `public int QueryAgentsNearFootprint(GridCoord minCell, int sizeX, int sizeY, float range, Span<int> results)` _(Method)_

Queries all agents within `range` of a rectangular grid footprint.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `minCell` | `GridCoord` | - | Bottom-left footprint coordinate. |
| `sizeX` | `int` | - | Footprint width in cells. |
| `sizeY` | `int` | - | Footprint height in cells. |
| `range` | `float` | - | Range outside the footprint edges. |
| `results` | `Span<int>` | - | Caller-owned span populated with matching agent IDs. |

- **Returns:** `int` — Number of agent IDs written into `results`.

---

## Siphome.RtsPathfinding.Avoidance

_Defined in `Runtime/Avoidance/CrowdAgent.cs`_

### `public struct CrowdAgent`

Represents the planar kinematic state and steering input of a single crowd agent on the XZ plane.

**Fields & Constants**

#### `public Vector2 DesiredFacing` _(Field)_

Gets or sets the optional normalized facing direction aligned when the agent is settled in formation.

- **Type:** `Vector2`

#### `public Vector2 Position` _(Field)_

Gets or sets the agent center position on the XZ plane.

- **Type:** `Vector2`

#### `public Vector2 Velocity` _(Field)_

Gets or sets the current planar velocity in world units per second.

- **Type:** `Vector2`

#### `public Vector2 DesiredDirection` _(Field)_

Gets or sets the desired normalized movement direction (or zero when idle).

- **Type:** `Vector2`

#### `public float Radius` _(Field)_

Gets or sets the collision radius of the agent.

- **Type:** `float`

#### `public float MaxSpeed` _(Field)_

Gets or sets the maximum movement speed in world units per second.

- **Type:** `float`

#### `public bool IsSettled` _(Field)_

Gets or sets a value indicating whether the agent has settled at its destination.

- **Type:** `bool`

#### `public bool IsKinematic` _(Field)_

Gets or sets a value indicating whether the agent is immovable by crowd collision pushes.

- **Type:** `bool`

#### `public int OrderGroupId` _(Field)_

Gets or sets the active movement order group identifier used to scope arrival propagation per squad.

- **Type:** `int`

**Constructors**

#### `public CrowdAgent(Vector2 position, float radius, float maxSpeed, bool isKinematic = false)` _(Constructor)_

Initializes a new `CrowdAgent` state.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `position` | `Vector2` | - | Initial XZ world position. |
| `radius` | `float` | - | Agent collision radius. |
| `maxSpeed` | `float` | - | Maximum movement speed. |
| `isKinematic` | `bool` | `false` | True if the agent cannot be pushed by neighbors. |

---

_Defined in `Runtime/Avoidance/CrowdAvoidanceSettings.cs`_

### `public sealed class CrowdAvoidanceSettings`

- **Attributes:** `[Serializable]`

Tunable parameters controlling local steering, turn rate, crowd separation, and obstacle repulsion.

**Fields & Constants**

#### `public float Acceleration` _(Field)_

Gets or sets the linear acceleration used to steer velocity toward the target velocity.

- **Type:** `float`

#### `public float MaxTurnDegreesPerSecond` _(Field)_

Gets or sets the maximum angular turn rate of velocity in degrees per second (0 for unlimited).

- **Type:** `float`

#### `public float SeparationWeight` _(Field)_

Gets or sets the weight applied to radial separation forces between nearby agents.

- **Type:** `float`

#### `public float TangentialBias` _(Field)_

Gets or sets the lateral steering bias used to break head-on movement deadlocks.

- **Type:** `float`

#### `public float NeighborPadding` _(Field)_

Gets or sets extra detection distance beyond combined agent radii for smooth avoidance.

- **Type:** `float`

#### `public float WallAvoidanceMargin` _(Field)_

Gets or sets extra margin outside blocked grid cells that triggers soft wall repulsion.

- **Type:** `float`

#### `public float WallAvoidanceWeight` _(Field)_

Gets or sets the weight applied to soft repulsion away from blocked grid cells.

- **Type:** `float`

#### `public int SolverIterations` _(Field)_

Gets or sets the number of hard depenetration iterations executed each simulation step.

- **Type:** `int`

#### `public float OverlapResolutionStiffness` _(Field)_

Gets or sets the positional correction factor [0, 1] applied when resolving overlapping agents.

- **Type:** `float`

---

_Defined in `Runtime/Avoidance/CrowdSimulator.cs`_

### `public sealed class CrowdSimulator`

Simulates local crowd avoidance, turn-rate limited steering, tangential deadlock breaking,
and obstacle depenetration with multi-threaded hot passes and zero GC allocations.

**Properties**

#### `public int ActiveCount { get; }` _(Property)_

Gets the number of currently active agents in the simulation.

- **Type:** `int`

#### `public CrowdAvoidanceSettings Settings { get; }` _(Property)_

Gets the active avoidance tuning settings.

- **Type:** `CrowdAvoidanceSettings`

**Constructors**

#### `public CrowdSimulator(CrowdAvoidanceSettings settings = null, float spatialHashCellSize = 2f, int initialCapacity = 128)` _(Constructor)_

Initializes a new `CrowdSimulator`.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `settings` | `CrowdAvoidanceSettings` | `null` | Tuning settings instance (or null to use defaults). |
| `spatialHashCellSize` | `float` | `2f` | Cell size for the internal neighbor hash grid. |
| `initialCapacity` | `int` | `128` | Initial agent capacity. |

**Methods**

#### `public int AddAgent(Vector2 position, float radius, float maxSpeed, bool isKinematic = false)` _(Method)_

Adds a new agent to the simulation and returns its stable integer handle.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `position` | `Vector2` | - | Initial XZ world position. |
| `radius` | `float` | - | Collision radius. |
| `maxSpeed` | `float` | - | Maximum movement speed. |
| `isKinematic` | `bool` | `false` | True if the agent cannot be pushed by neighbors. |

- **Returns:** `int` — Stable agent identifier used for subsequent queries and updates.

#### `public bool RemoveAgent(int agentId)` _(Method)_

Removes an agent by its stable identifier in O(1) time via swap-remove.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `agentId` | `int` | - | Identifier returned by `AddAgent`. |

- **Returns:** `bool` — True if the agent existed and was removed; otherwise false.

#### `public bool IsValidAgent(int agentId)` _(Method)_

Checks whether `agentId` currently refers to an active agent.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `agentId` | `int` | - | Agent identifier. |

- **Returns:** `bool` — True if valid and active; otherwise false.

#### `public CrowdAgent GetAgent(int agentId)` _(Method)_

Gets a copy of the state of an active agent by its stable identifier.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `agentId` | `int` | - | Agent identifier. |

- **Returns:** `CrowdAgent` — Current agent state.

#### `public CrowdAgent GetAgentAtDenseIndex(int denseIndex)` _(Method)_

Gets a copy of the agent state at a dense iteration index [0, ActiveCount).

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `denseIndex` | `int` | - | Dense index. |

- **Returns:** `CrowdAgent` — Current agent state.

#### `public int GetAgentIdAtDenseIndex(int denseIndex)` _(Method)_

Gets the stable identifier of the agent stored at `denseIndex`.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `denseIndex` | `int` | - | Dense index in [0, ActiveCount). |

- **Returns:** `int` — Stable agent identifier.

#### `public bool IsBlockedBySettledNeighbor(int agentId)` _(Method)_

Returns whether the agent contacted a settled neighbor from the same order group blocking its desired direction.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `agentId` | `int` | - | Agent identifier. |

- **Returns:** `bool` — True if a settled same-group neighbor is directly blocking forward movement.

#### `public void SetOrderGroupId(int agentId, int orderGroupId)` _(Method)_

Assigns the active movement order group identifier for an agent so arrival propagation stays scoped to its squad.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `agentId` | `int` | - | Agent identifier. |
| `orderGroupId` | `int` | - | Order group identifier. |

#### `public void SetSettled(int agentId, bool settled)` _(Method)_

Updates the settled state of an agent.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `agentId` | `int` | - | Agent identifier. |
| `settled` | `bool` | - | True if settled at destination; false if still navigating. |

#### `public void SetDesiredDirection(int agentId, Vector2 direction)` _(Method)_

Updates the desired planar movement direction for an agent.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `agentId` | `int` | - | Agent identifier. |
| `direction` | `Vector2` | - | Normalized movement direction, or zero when stopped. |

#### `public void SetPosition(int agentId, Vector2 position)` _(Method)_

Teleports an agent to a new planar position and resets its velocity.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `agentId` | `int` | - | Agent identifier. |
| `position` | `Vector2` | - | New XZ world position. |

#### `public void Step(IGridMap grid, float deltaTime)` _(Method)_

Advances the crowd simulation by `deltaTime` seconds against `grid`.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `grid` | `IGridMap` | - | Navigation grid used for obstacle avoidance and position clamping. |
| `deltaTime` | `float` | - | Simulation time step in seconds. |

#### `public void SetDesiredFacing(int agentId, Vector2 facing)` _(Method)_

Sets the target facing direction used to align settled agents into uniform formation orientation.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `agentId` | `int` | - | Agent identifier. |
| `facing` | `Vector2` | - | Normalized planar facing direction, or zero to keep current orientation. |

#### `public int QueryAgentsInRadius(Vector2 center, float radius, Span<int> results, int excludeAgentId = -1, bool includeAgentRadius = true)` _(Method)_

Queries all active agents whose collision circles overlap the specified circle.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `center` | `Vector2` | - | Planar XZ query center. |
| `radius` | `float` | - | Query radius in world units. |
| `results` | `Span<int>` | - | Caller-owned span populated with matching agent IDs. |
| `excludeAgentId` | `int` | `-1` | Optional agent ID to exclude from results (-1 for none). |
| `includeAgentRadius` | `bool` | `true` | If true, tests edge-to-circle overlap (radius + other.Radius); otherwise tests centers. |

- **Returns:** `int` — Number of agent IDs written into `results`.

#### `public int QueryTouchingAgents(int agentId, float extraRange, Span<int> results)` _(Method)_

Finds all other agents currently touching or within `extraRange` of `agentId`'s collision edge.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `agentId` | `int` | - | Source agent identifier. |
| `extraRange` | `float` | - | Extra distance beyond combined radii (e.g. 0.05f for physical contact, or weapon range). |
| `results` | `Span<int>` | - | Caller-owned span populated with matching agent IDs. |

- **Returns:** `int` — Number of neighbor agent IDs written into `results`.

#### `public bool TryGetClosestAgent(Vector2 center, float maxRadius, out int closestAgentId, out float edgeDistance, int excludeAgentId = -1, bool includeAgentRadius = true)` _(Method)_

Finds the closest active agent to `center` within `maxRadius`.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `center` | `Vector2` | - | Planar XZ query center. |
| `maxRadius` | `float` | - | Maximum search radius. |
| `closestAgentId` | `out int` | - | Identifier of the closest agent, or -1 if none found. |
| `edgeDistance` | `out float` | - | Distance from `center` to the agent's collision edge (negative if overlapping). |
| `excludeAgentId` | `int` | `-1` | Optional agent ID to exclude (-1 for none). |
| `includeAgentRadius` | `bool` | `true` | If true, measures and filters against agent collision edges. |

- **Returns:** `bool` — True if an agent was found within range; otherwise false.

#### `public bool AreAgentsInRange(int agentIdA, int agentIdB, float maxEdgeDistance)` _(Method)_

Checks in O(1) time whether two agents are within `maxEdgeDistance` between their collision edges.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `agentIdA` | `int` | - | First agent identifier. |
| `agentIdB` | `int` | - | Second agent identifier. |
| `maxEdgeDistance` | `float` | - | Maximum allowed gap between collision edges. |

- **Returns:** `bool` — True if both agents are valid and within range; otherwise false.

#### `public int QueryAgentsInAabbRange(Vector2 aabbMin, Vector2 aabbMax, float maxEdgeDistance, Span<int> results, int excludeAgentId = -1)` _(Method)_

Queries all active agents whose collision circles are within `maxEdgeDistance`
of an axis-aligned world XZ rectangle (e.g. a building footprint).

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `aabbMin` | `Vector2` | - | Minimum XZ corner of the structure AABB. |
| `aabbMax` | `Vector2` | - | Maximum XZ corner of the structure AABB. |
| `maxEdgeDistance` | `float` | - | Maximum allowed gap from agent edge to the rectangle edge. |
| `results` | `Span<int>` | - | Caller-owned span populated with matching agent IDs. |
| `excludeAgentId` | `int` | `-1` | Optional agent ID to exclude (-1 for none). |

- **Returns:** `int` — Number of agent IDs written into `results`.

#### `public bool IsAgentInAabbRange(int agentId, Vector2 aabbMin, Vector2 aabbMax, float maxEdgeDistance)` _(Method)_

Checks in O(1) time whether `agentId` is within `maxEdgeDistance`
of an axis-aligned XZ rectangle (e.g. melee or ranged attack check against a building).

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `agentId` | `int` | - | Agent identifier. |
| `aabbMin` | `Vector2` | - | Minimum XZ corner of the structure AABB. |
| `aabbMax` | `Vector2` | - | Maximum XZ corner of the structure AABB. |
| `maxEdgeDistance` | `float` | - | Maximum allowed gap from the agent edge to the rectangle edge. |

- **Returns:** `bool` — True if valid and within range; otherwise false.

#### `public float GetDistanceToAabbEdge(int agentId, Vector2 aabbMin, Vector2 aabbMax)` _(Method)_

Computes the signed edge distance from `agentId`'s collision circle to an axis-aligned XZ rectangle.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `agentId` | `int` | - | Agent identifier. |
| `aabbMin` | `Vector2` | - | Minimum XZ corner of the rectangle. |
| `aabbMax` | `Vector2` | - | Maximum XZ corner of the rectangle. |

- **Returns:** `float` — Distance in world units (0 or negative if touching/overlapping; `float.MaxValue` if invalid ID).

#### `public bool IsAgentTouchingBlockedCell(IGridMap grid, int agentId, float tolerance, out GridCoord closestBlockedCell)` _(Method)_

Checks whether `agentId` is touching or overlapping any blocked obstacle cell or map boundary in `grid`.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `grid` | `IGridMap` | - | Navigation grid. |
| `agentId` | `int` | - | Agent identifier. |
| `tolerance` | `float` | - | Extra contact margin beyond the agent's collision radius. |
| `closestBlockedCell` | `out GridCoord` | - | Coordinate of the nearest contacting blocked cell if true. |

- **Returns:** `bool` — True if contacting a blocked cell or map border; otherwise false.

---

## Siphome.RtsPathfinding.Components

_Defined in `Runtime/Components/RtsAgentComponent.cs`_

### `public sealed class RtsAgentComponent`

- **Inherits / Implements:** `MonoBehaviour`

- **Attributes:** `[DisallowMultipleComponent]`

Prefab bridge component that registers a Unity GameObject as an agent in `RtsCrowdWorld`
and synchronizes its Transform with the planar crowd simulation and baked terrain heights.

**Properties**

#### `public int AgentId { get; }` _(Property)_

Gets the active agent identifier inside `CrowdSimulator`, or -1 if unregistered.

- **Type:** `int`

#### `public float CollisionRadius { get; }` _(Property)_

Gets the active collision radius resolved from `RtsUnitProfile` or local fallback fields.

- **Type:** `float`

#### `public float MoveSpeed { get; }` _(Property)_

Gets the active move speed resolved from `RtsUnitProfile` or local fallback fields.

- **Type:** `float`

#### `public bool IsKinematic { get; }` _(Property)_

Gets a value indicating whether this agent is immovable by neighbor pushes.

- **Type:** `bool`

#### `public int FootprintSize { get; }` _(Property)_

Gets the discrete square footprint size in grid cells resolved from `RtsUnitProfile` or local fallback.

- **Type:** `int`

**Methods**

#### `public void BindWorld(RtsCrowdWorld world)` _(Method)_

Explicitly injects the target `RtsCrowdWorld` (recommended for pooled or factory-spawned prefabs).

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `world` | `RtsCrowdWorld` | - | Target navigation world. |

#### `public void Warp(Vector3 worldPosition)` _(Method)_

Teleports both the Transform and the underlying simulation agent to a new world position.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `worldPosition` | `Vector3` | - | Target world-space position. |

#### `public bool OrderMove(Vector3 worldPosition)` _(Method)_

Orders this unit to move to a world-space point using its own footprint clearance.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `worldPosition` | `Vector3` | - | Destination in world space. |

- **Returns:** `bool` — True if a reachable path was assigned.

#### `public bool OrderSurround(int targetAgentId)` _(Method)_

Orders this unit to surround another target unit in a 360-degree melee ring.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `targetAgentId` | `int` | - | Target agent identifier. |

- **Returns:** `bool` — True if surround steering started.

#### `public void OrderStop()` _(Method)_

Immediately stops this unit's current navigation order.

---

_Defined in `Runtime/Components/RtsBuildingComponent.cs`_

### `public sealed class RtsBuildingComponent`

- **Inherits / Implements:** `MonoBehaviour`, `IRtsDynamicFootprint`

- **Attributes:** `[DisallowMultipleComponent]`

Prefab bridge component for interactive RTS buildings (Town Halls, Barracks, Towers, Farms).
Excluded from static terrain baking; occupies dynamic `CellFlags.BlockedStructure` cells,
supports placement validation, grid snapping, and perimeter attack targeting.

**Properties**

#### `public int SizeX { get; }` _(Property)_

Gets the horizontal footprint size in grid cells.

- **Type:** `int`

#### `public int SizeY { get; }` _(Property)_

Gets the vertical footprint size in grid cells.

- **Type:** `int`

#### `public bool IsTargetable { get; }` _(Property)_

Gets a value indicating whether units may approach this building's perimeter to attack or interact.

- **Type:** `bool`

#### `public float HeightOffset { get; }` _(Property)_

Gets the vertical offset added to terrain surface height when snapping this building to the grid.

- **Type:** `float`

#### `public bool IsRegistered { get; }` _(Property)_

Gets a value indicating whether this building is currently occupying cells in `RtsCrowdWorld`.

- **Type:** `bool`

**Methods**

#### `public void BindWorld(RtsCrowdWorld world)` _(Method)_

Explicitly binds this building to `world` and registers its footprint.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `world` | `RtsCrowdWorld` | - | Target navigation world. |

#### `public GridCoord ComputeMinCell(IGridMap grid)` _(Method)_

Computes the bottom-left grid coordinate centered on this building's current XZ position.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `grid` | `IGridMap` | - | Navigation grid. |

- **Returns:** `GridCoord` — Bottom-left footprint coordinate.

#### `public Vector3 ComputeSnappedWorldPosition(IGridMap grid)` _(Method)_

Computes the grid-snapped world center position (including baked terrain height) for this building.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `grid` | `IGridMap` | - | Navigation grid. |

- **Returns:** `Vector3` — Snapped world-space position.

---

_Defined in `Runtime/Components/RtsBuildingProfile.cs`_

### `public sealed class RtsBuildingProfile`

- **Inherits / Implements:** `ScriptableObject`

- **Attributes:** `[CreateAssetMenu(fileName = "BuildingProfile", menuName = "Siphome/RTS Pathfinding/Building Profile")]`

Reusable ScriptableObject defining discrete WC3-style building footprint and targeting properties.

**Properties**

#### `public int SizeX { get; }` _(Property)_

Gets the horizontal footprint size in grid cells (e.g. 4 for Farm, 6 for Barracks, 8 for Town Hall).

- **Type:** `int`

#### `public int SizeY { get; }` _(Property)_

Gets the vertical footprint size in grid cells.

- **Type:** `int`

#### `public bool IsTargetable { get; }` _(Property)_

Gets a value indicating whether units can target this building for attack/repair perimeter approach.

- **Type:** `bool`

#### `public float DefaultMeleeApproachRange { get; }` _(Property)_

Gets the default melee approach range from the outer wall of this building.

- **Type:** `float`

---

_Defined in `Runtime/Components/RtsObstacleComponent.cs`_

### `public sealed class RtsObstacleComponent`

- **Inherits / Implements:** `MonoBehaviour`, `IRtsDynamicFootprint`

- **Attributes:** `[DisallowMultipleComponent]`

Prefab bridge component for dynamic barricades and destructible obstacles that occupies
and frees a discrete WC3-style rectangular grid footprint and tracks runtime transform movement.

**Properties**

#### `public int SizeX { get; }` _(Property)_

Gets the horizontal footprint size in grid cells.

- **Type:** `int`

#### `public int SizeY { get; }` _(Property)_

Gets the vertical footprint size in grid cells.

- **Type:** `int`

#### `public bool IsRegistered { get; }` _(Property)_

Gets a value indicating whether this obstacle is currently registered in `RtsCrowdWorld`.

- **Type:** `bool`

**Methods**

#### `public void BindWorld(RtsCrowdWorld world)` _(Method)_

Explicitly injects the target `RtsCrowdWorld` and occupies the grid footprint.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `world` | `RtsCrowdWorld` | - | Target navigation world. |

#### `public GridCoord ComputeMinCell(IGridMap grid)` _(Method)_

Computes the bottom-left grid anchor coordinate centered on this Transform's current XZ position.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `grid` | `IGridMap` | - | Target navigation grid. |

- **Returns:** `GridCoord` — Bottom-left footprint cell coordinate.

---

_Defined in `Runtime/Components/RtsStaticObstacleComponent.cs`_

### `public sealed class RtsStaticObstacleComponent`

- **Inherits / Implements:** `MonoBehaviour`

- **Attributes:** `[DisallowMultipleComponent]`

Authoring component for non-attackable static environment obstacles (rocks, ruins, fences, cliffs).
Baked directly into `NavigationMapAsset` as `CellFlags.BlockedTerrain` with zero runtime overhead.

**Properties**

#### `public int SizeX { get; }` _(Property)_

Gets the horizontal static obstacle size in grid cells.

- **Type:** `int`

#### `public int SizeY { get; }` _(Property)_

Gets the vertical static obstacle size in grid cells.

- **Type:** `int`

#### `public bool BakeIntoMapAsset { get; }` _(Property)_

Gets a value indicating whether `Editor.TerrainMapBaker` bakes this obstacle into the map asset.

- **Type:** `bool`

**Methods**

#### `public GridCoord ComputeMinCell(IGridMap grid)` _(Method)_

Computes the bottom-left grid coordinate centered on this obstacle's XZ position.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `grid` | `IGridMap` | - | Navigation grid. |

- **Returns:** `GridCoord` — Bottom-left footprint cell coordinate.

---

_Defined in `Runtime/Components/RtsUnitAnimator.cs`_

### `public sealed class RtsUnitAnimator`

- **Inherits / Implements:** `MonoBehaviour`

- **Attributes:** `[DisallowMultipleComponent]`, `[RequireComponent(typeof(RtsAgentComponent))]`

Drives Unity `Animator` idle and run parameters from the planar velocity
and settled state of a sibling `RtsAgentComponent` without per-frame GC allocations.

**Properties**

#### `public bool IsRunning { get; }` _(Property)_

Gets a value indicating whether the unit is currently considered running.

- **Type:** `bool`

**Methods**

#### `public void RefreshAnimatorParameters()` _(Method)_

Recomputes cached parameter hashes and scans the attached `Animator` controller.

---

_Defined in `Runtime/Components/RtsUnitProfile.cs`_

### `public sealed class RtsUnitProfile`

- **Inherits / Implements:** `ScriptableObject`

- **Attributes:** `[CreateAssetMenu(fileName = "UnitProfile", menuName = "Siphome/RTS Pathfinding/Unit Profile")]`

Reusable ScriptableObject defining discrete WC3-style unit navigation and movement parameters.

**Properties**

#### `public int FootprintSize { get; }` _(Property)_

Gets the discrete square pathing footprint in grid cells (e.g. 1 for Footman, 2 for Knight).

- **Type:** `int`

#### `public float CollisionRadius { get; }` _(Property)_

Gets the local crowd avoidance collision radius in world units.

- **Type:** `float`

#### `public float MoveSpeed { get; }` _(Property)_

Gets the maximum planar movement speed in world units per second.

- **Type:** `float`

#### `public float VisualTurnDegreesPerSecond { get; }` _(Property)_

Gets the visual rotation speed in degrees per second.

- **Type:** `float`

#### `public bool IsKinematic { get; }` _(Property)_

Gets a value indicating whether this unit is immovable by neighbor pushes.

- **Type:** `bool`

---

## Siphome.RtsPathfinding.Grid

_Defined in `Runtime/Grid/CellFlags.cs`_

### `public enum CellFlags`

- **Inherits / Implements:** `byte`

- **Attributes:** `[Flags]`

Bitmask flags describing terrain and occupancy state of a grid cell.

- `None = 0` — Cell is clear and traversable.
- `BlockedTerrain = 1 << 0` — Cell is permanently blocked by static terrain or cliffs.
- `BlockedStructure = 1 << 1` — Cell is dynamically blocked by a structure or destructible obstacle.
- `ImpassableMask = BlockedTerrain | BlockedStructure` — Combined mask of all flags that prevent ground traversal.

---

_Defined in `Runtime/Grid/ClearanceMap.cs`_

### `public sealed class ClearanceMap`

Computes and caches square clearance values for each grid cell so multi-cell units (e.g. 2x2 Knights)
only navigate through passages wide enough for their discrete footprint.

**Properties**

#### `public int Width { get; }` _(Property)_

Gets the grid width of the cached clearance map.

- **Type:** `int`

#### `public int Height { get; }` _(Property)_

Gets the grid height of the cached clearance map.

- **Type:** `int`

#### `public int CachedGridVersion { get; }` _(Property)_

Gets the `IGridMap.Version` snapshot from the last clearance computation.

- **Type:** `int`

**Methods**

#### `public void EnsureUpToDate(IGridMap grid)` _(Method)_

Rebuilds the clearance buffer if `grid` has mutated since the last update.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `grid` | `IGridMap` | - | Source navigation grid. |

#### `public int GetClearance(int anchorX, int anchorY)` _(Method)_

Gets the maximum square footprint size (in cells) anchored at bottom-left (`anchorX`, `anchorY`).

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `anchorX` | `int` | - | Bottom-left anchor X index. |
| `anchorY` | `int` | - | Bottom-left anchor Y index. |

- **Returns:** `int` — Clearance size in cells (0 if blocked or out of bounds).

#### `public bool IsTraversable(int anchorX, int anchorY, int footprintSize)` _(Method)_

Checks whether a unit with a square `footprintSize` can occupy the anchor cell.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `anchorX` | `int` | - | Bottom-left anchor X index. |
| `anchorY` | `int` | - | Bottom-left anchor Y index. |
| `footprintSize` | `int` | - | Square unit footprint size in cells (e.g. 1 for 1x1, 2 for 2x2). |

- **Returns:** `bool` — True if all cells within the footprint are walkable; otherwise false.

#### `public bool CanTraverseDirection(int fromX, int fromY, int dx, int dy, int footprintSize)` _(Method)_

Checks whether stepping diagonally or cardinally from an anchor cell keeps the full unit footprint clear of corners.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `fromX` | `int` | - | Origin anchor X index. |
| `fromY` | `int` | - | Origin anchor Y index. |
| `dx` | `int` | - | Horizontal step delta (-1, 0, or 1). |
| `dy` | `int` | - | Vertical step delta (-1, 0, or 1). |
| `footprintSize` | `int` | - | Square unit footprint size in cells. |

- **Returns:** `bool` — True if movement does not clip blocked corners.

#### `public static GridCoord WorldToAnchor(IGridMap grid, Vector3 worldPosition, int footprintSize)` _(Method)_

Converts a unit world-space center position into its bottom-left anchor cell coordinate for `footprintSize`.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `grid` | `IGridMap` | - | Navigation grid. |
| `worldPosition` | `Vector3` | - | Unit world-space center. |
| `footprintSize` | `int` | - | Square unit footprint size in cells. |

- **Returns:** `GridCoord` — Bottom-left anchor grid coordinate.

#### `public static Vector3 AnchorToWorldCenter(IGridMap grid, GridCoord anchor, int footprintSize, float worldY = 0f)` _(Method)_

Converts a bottom-left anchor coordinate into the world-space center of the `footprintSize` square.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `grid` | `IGridMap` | - | Navigation grid. |
| `anchor` | `GridCoord` | - | Bottom-left anchor coordinate. |
| `footprintSize` | `int` | - | Square unit footprint size in cells. |
| `worldY` | `float` | `0f` | Optional world Y height. |

- **Returns:** `Vector3` — World-space center of the footprint.

---

_Defined in `Runtime/Grid/GridCoord.cs`_

### `public readonly struct GridCoord`

- **Inherits / Implements:** `IEquatable<GridCoord>`

Represents an immutable 2D integer coordinate on the navigation grid.

**Properties**

#### `public int X { get; }` _(Property)_

Gets the horizontal grid index along the world X axis.

- **Type:** `int`

#### `public int Y { get; }` _(Property)_

Gets the vertical grid index along the world Z axis.

- **Type:** `int`

**Constructors**

#### `public GridCoord(int x, int y)` _(Constructor)_

Initializes a new instance of `GridCoord`.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `x` | `int` | - | Horizontal grid coordinate. |
| `y` | `int` | - | Vertical grid coordinate. |

**Methods**

#### `public bool Equals(GridCoord other)` _(Method)_

Determines whether this coordinate equals another `GridCoord`.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `other` | `GridCoord` | - | Coordinate to compare with. |

- **Returns:** `bool` — True if both X and Y match; otherwise false.

#### `public override bool Equals(object obj)` _(Method)_

_(Inherits interface/base documentation)_

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `obj` | `object` | - | - |

- **Returns:** `bool`

#### `public override int GetHashCode()` _(Method)_

_(Inherits interface/base documentation)_

- **Returns:** `int`

#### `public override string ToString()` _(Method)_

_(Inherits interface/base documentation)_

- **Returns:** `string`

**Operators**

#### `public static bool operator ==(GridCoord left, GridCoord right)` _(Operator)_

Checks equality between two grid coordinates.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `left` | `GridCoord` | - | Left operand. |
| `right` | `GridCoord` | - | Right operand. |

#### `public static bool operator !=(GridCoord left, GridCoord right)` _(Operator)_

Checks inequality between two grid coordinates.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `left` | `GridCoord` | - | Left operand. |
| `right` | `GridCoord` | - | Right operand. |

---

_Defined in `Runtime/Grid/GridMap.cs`_

### `public sealed class GridMap`

- **Inherits / Implements:** `IGridMap`

Flat-array 2D navigation grid supporting static terrain flags, traversal costs,
optional baked terrain heights, and reference-counted dynamic structure footprints.

**Properties**

#### `public int Width { get; }` _(Property)_

_(Inherits interface/base documentation)_

- **Type:** `int`

#### `public int Height { get; }` _(Property)_

_(Inherits interface/base documentation)_

- **Type:** `int`

#### `public int CellCount { get; }` _(Property)_

_(Inherits interface/base documentation)_

- **Type:** `int`

#### `public float CellSize { get; }` _(Property)_

_(Inherits interface/base documentation)_

- **Type:** `float`

#### `public Vector3 Origin { get; }` _(Property)_

_(Inherits interface/base documentation)_

- **Type:** `Vector3`

#### `public int Version { get; private set; }` _(Property)_

_(Inherits interface/base documentation)_

- **Type:** `int`

#### `public bool HasHeightData { get; }` _(Property)_

_(Inherits interface/base documentation)_

- **Type:** `bool`

**Constructors**

#### `public GridMap(int width, int height, float cellSize, Vector3 origin)` _(Constructor)_

Initializes a new `GridMap` with uniform default traversal costs.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `width` | `int` | - | Number of cells along the X axis. |
| `height` | `int` | - | Number of cells along the Z axis. |
| `cellSize` | `float` | - | World-space side length of a cell. |
| `origin` | `Vector3` | - | World-space bottom-left corner of cell (0, 0). |

**Methods**

#### `public bool InBounds(int x, int y)` _(Method)_

_(Inherits interface/base documentation)_

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `x` | `int` | - | - |
| `y` | `int` | - | - |

- **Returns:** `bool`

#### `public bool InBounds(GridCoord coord)` _(Method)_

_(Inherits interface/base documentation)_

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `coord` | `GridCoord` | - | - |

- **Returns:** `bool`

#### `public int ToIndex(int x, int y)` _(Method)_

_(Inherits interface/base documentation)_

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `x` | `int` | - | - |
| `y` | `int` | - | - |

- **Returns:** `int`

#### `public GridCoord ToCoord(int index)` _(Method)_

_(Inherits interface/base documentation)_

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `index` | `int` | - | - |

- **Returns:** `GridCoord`

#### `public GridCoord WorldToGrid(Vector3 worldPosition)` _(Method)_

_(Inherits interface/base documentation)_

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `worldPosition` | `Vector3` | - | - |

- **Returns:** `GridCoord`

#### `public Vector3 GridToWorld(GridCoord coord, float worldY = 0f)` _(Method)_

_(Inherits interface/base documentation)_

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `coord` | `GridCoord` | - | - |
| `worldY` | `float` | `0f` | - |

- **Returns:** `Vector3`

#### `public bool IsWalkable(int x, int y)` _(Method)_

_(Inherits interface/base documentation)_

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `x` | `int` | - | - |
| `y` | `int` | - | - |

- **Returns:** `bool`

#### `public bool IsWalkableByIndex(int index)` _(Method)_

_(Inherits interface/base documentation)_

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `index` | `int` | - | - |

- **Returns:** `bool`

#### `public CellFlags GetFlagsByIndex(int index)` _(Method)_

_(Inherits interface/base documentation)_

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `index` | `int` | - | - |

- **Returns:** `CellFlags`

#### `public byte GetCostByIndex(int index)` _(Method)_

_(Inherits interface/base documentation)_

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `index` | `int` | - | - |

- **Returns:** `byte`

#### `public float GetHeightByIndex(int index)` _(Method)_

_(Inherits interface/base documentation)_

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `index` | `int` | - | - |

- **Returns:** `float`

#### `public float SampleHeightWorld(float worldX, float worldZ)` _(Method)_

_(Inherits interface/base documentation)_

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `worldX` | `float` | - | - |
| `worldZ` | `float` | - | - |

- **Returns:** `float`

#### `public void SetHeights(float[] heights)` _(Method)_

Assigns baked world-space surface height samples matching `CellCount`.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `heights` | `float[]` | - | Flat height array indexed by `ToIndex`. |

#### `public void ApplyBakedData(CellFlags[] flags, byte[] costs, float[] heights)` _(Method)_

Bulk-applies pre-baked flags, costs, and optional height samples onto the grid.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `flags` | `CellFlags[]` | - | Flat cell flags array. |
| `costs` | `byte[]` | - | Flat cell cost array. |
| `heights` | `float[]` | - | Optional flat cell heights array, or null for flat grids. |

#### `public void SetTerrainBlocked(int x, int y, bool blocked)` _(Method)_

Sets or clears the static terrain obstacle flag for a cell.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `x` | `int` | - | Horizontal grid index. |
| `y` | `int` | - | Vertical grid index. |
| `blocked` | `bool` | - | True to mark as blocked terrain; false to clear. |

#### `public void SetCost(int x, int y, byte cost)` _(Method)_

Sets the traversal cost multiplier for a cell.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `x` | `int` | - | Horizontal grid index. |
| `y` | `int` | - | Vertical grid index. |
| `cost` | `byte` | - | Traversal cost (clamped to at least 1). |

#### `public void SetStructureFootprint(int minX, int minY, int sizeX, int sizeY, bool occupy)` _(Method)_

Increments or decrements the dynamic structure occupancy over a rectangular footprint.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `minX` | `int` | - | Minimum horizontal grid index (inclusive). |
| `minY` | `int` | - | Minimum vertical grid index (inclusive). |
| `sizeX` | `int` | - | Footprint width in cells. |
| `sizeY` | `int` | - | Footprint height in cells. |
| `occupy` | `bool` | - | True when placing a structure; false when removing it. |

---

_Defined in `Runtime/Grid/GridMapSerializer.cs`_

### `public static class GridMapSerializer`

Binary serializer and deserializer for `GridMap` data including flags, costs, and heightmaps.

**Methods**

#### `public static byte[] Serialize(IGridMap grid)` _(Method)_

Serializes an `IGridMap` into a compact binary byte array.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `grid` | `IGridMap` | - | Source grid to serialize. |

- **Returns:** `byte[]` — Binary payload ready for asset or file storage.

#### `public static GridMap Deserialize(byte[] data)` _(Method)_

Reconstructs a `GridMap` from a binary payload produced by `Serialize`.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `data` | `byte[]` | - | Binary payload bytes. |

- **Returns:** `GridMap` — Populated `GridMap` instance.

---

_Defined in `Runtime/Grid/IGridMap.cs`_

### `public interface IGridMap`

Read-only view of the navigation grid consumed by pathfinding and avoidance systems.

**Properties**

#### `int Width { get; }` _(Property)_

Gets the number of cells along the X axis.

- **Type:** `int`

#### `int Height { get; }` _(Property)_

Gets the number of cells along the Z axis.

- **Type:** `int`

#### `int CellCount { get; }` _(Property)_

Gets the total number of cells in the grid.

- **Type:** `int`

#### `float CellSize { get; }` _(Property)_

Gets the world-space side length of a single square cell.

- **Type:** `float`

#### `Vector3 Origin { get; }` _(Property)_

Gets the world-space bottom-left corner of cell (0, 0).

- **Type:** `Vector3`

#### `int Version { get; }` _(Property)_

Gets a monotonically increasing version counter incremented on any grid state mutation.

- **Type:** `int`

#### `bool HasHeightData { get; }` _(Property)_

Gets a value indicating whether per-cell terrain height samples are stored on this grid.

- **Type:** `bool`

**Methods**

#### `bool InBounds(int x, int y)` _(Method)_

Checks whether the specified grid indices lie within grid bounds.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `x` | `int` | - | Horizontal grid index. |
| `y` | `int` | - | Vertical grid index. |

- **Returns:** `bool` — True if inside bounds; otherwise false.

#### `bool InBounds(GridCoord coord)` _(Method)_

Checks whether the specified coordinate lies within grid bounds.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `coord` | `GridCoord` | - | Grid coordinate. |

- **Returns:** `bool` — True if inside bounds; otherwise false.

#### `int ToIndex(int x, int y)` _(Method)_

Converts 2D grid indices into a flat 1D array index.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `x` | `int` | - | Horizontal grid index. |
| `y` | `int` | - | Vertical grid index. |

- **Returns:** `int` — Flat array index.

#### `GridCoord ToCoord(int index)` _(Method)_

Converts a flat 1D array index back into a 2D grid coordinate.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `index` | `int` | - | Flat array index. |

- **Returns:** `GridCoord` — Corresponding 2D grid coordinate.

#### `GridCoord WorldToGrid(Vector3 worldPosition)` _(Method)_

Converts a world-space position on the XZ plane into a grid coordinate.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `worldPosition` | `Vector3` | - | World-space position. |

- **Returns:** `GridCoord` — Grid coordinate containing the position (may be out of bounds).

#### `Vector3 GridToWorld(GridCoord coord, float worldY = 0f)` _(Method)_

Converts a grid coordinate into the world-space center of that cell.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `coord` | `GridCoord` | - | Grid coordinate. |
| `worldY` | `float` | `0f` | Optional world Y height. |

- **Returns:** `Vector3` — World-space center position.

#### `bool IsWalkable(int x, int y)` _(Method)_

Determines whether the specified cell is in bounds and traversable.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `x` | `int` | - | Horizontal grid index. |
| `y` | `int` | - | Vertical grid index. |

- **Returns:** `bool` — True if walkable; otherwise false.

#### `bool IsWalkableByIndex(int index)` _(Method)_

Determines whether the cell at the given flat index is traversable.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `index` | `int` | - | Flat cell index within bounds. |

- **Returns:** `bool` — True if walkable; otherwise false.

#### `CellFlags GetFlagsByIndex(int index)` _(Method)_

Gets the bitmask flags for a cell at the specified flat index.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `index` | `int` | - | Flat cell index within bounds. |

- **Returns:** `CellFlags` — Cell flags.

#### `byte GetCostByIndex(int index)` _(Method)_

Gets the traversal cost multiplier for a cell at the specified flat index.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `index` | `int` | - | Flat cell index within bounds. |

- **Returns:** `byte` — Traversal cost (minimum 1).

#### `float GetHeightByIndex(int index)` _(Method)_

Gets the baked world-space surface height at the specified flat cell index.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `index` | `int` | - | Flat cell index within bounds. |

- **Returns:** `float` — Surface height (or `Origin`.y if no height data is present).

#### `float SampleHeightWorld(float worldX, float worldZ)` _(Method)_

Samples a bilinearly interpolated terrain surface height at a world-space XZ coordinate.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `worldX` | `float` | - | World X coordinate. |
| `worldZ` | `float` | - | World Z coordinate. |

- **Returns:** `float` — Interpolated surface height in world space.

---

_Defined in `Runtime/Grid/NavigationMapAsset.cs`_

### `public sealed class NavigationMapAsset`

- **Inherits / Implements:** `ScriptableObject`

- **Attributes:** `[CreateAssetMenu(fileName = "NavigationMap", menuName = "Siphome/RTS Pathfinding/Navigation Map Asset")]`

Baked binary navigation map stored as a lightweight ScriptableObject asset for fast runtime loading.

**Properties**

#### `public int Width { get; }` _(Property)_

Gets the baked grid width in cells.

- **Type:** `int`

#### `public int Height { get; }` _(Property)_

Gets the baked grid height in cells.

- **Type:** `int`

#### `public float CellSize { get; }` _(Property)_

Gets the baked cell world size.

- **Type:** `float`

#### `public Vector3 Origin { get; }` _(Property)_

Gets the baked world-space origin.

- **Type:** `Vector3`

#### `public int BlockedCellCount { get; }` _(Property)_

Gets the number of impassable cells recorded during baking.

- **Type:** `int`

#### `public bool HasHeightData { get; }` _(Property)_

Gets a value indicating whether heightmap samples are included.

- **Type:** `bool`

#### `public bool HasValidData { get; }` _(Property)_

Gets a value indicating whether valid baked binary data is stored in this asset.

- **Type:** `bool`

**Methods**

#### `public void StoreBakedGrid(IGridMap grid)` _(Method)_

Stores serialized grid data and Inspector metadata inside this asset.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `grid` | `IGridMap` | - | Baked source grid. |

#### `public GridMap CreateGridMap()` _(Method)_

Creates a runtime `GridMap` instance populated from the baked binary payload.

- **Returns:** `GridMap` — Loaded `GridMap` ready for pathfinding and avoidance.

---

## Siphome.RtsPathfinding.Pathfinding

_Defined in `Runtime/Pathfinding/AStarPathfinder.cs`_

### `public sealed class AStarPathfinder`

Reusable zero-allocation 8-directional A* pathfinder supporting 1x1 and multi-cell (KxK) unit footprints.

**Constructors**

#### `public AStarPathfinder(int initialCapacity = 256)` _(Constructor)_

Initializes a new `AStarPathfinder` pre-allocated for the given cell count.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `initialCapacity` | `int` | `256` | Initial grid cell capacity. |

**Methods**

#### `public bool TryFindPath(IGridMap grid, GridCoord start, GridCoord goal, List<GridCoord> resultPath)` _(Method)_

Finds a shortest walkable path for a 1x1 unit from `start` to `goal`.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `grid` | `IGridMap` | - | Navigation grid to query. |
| `start` | `GridCoord` | - | Start cell coordinate. |
| `goal` | `GridCoord` | - | Goal cell coordinate. |
| `resultPath` | `List<GridCoord>` | - | Caller-owned list populated with path coordinates. |

- **Returns:** `bool` — True if a valid path was found; otherwise false.

#### `public bool TryFindPath(IGridMap grid, ClearanceMap clearance, GridCoord startAnchor, GridCoord goalAnchor, int footprintSize, List<GridCoord> resultPath)` _(Method)_

Finds a shortest walkable path for a square `footprintSize` unit using `clearance`.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `grid` | `IGridMap` | - | Navigation grid to query. |
| `clearance` | `ClearanceMap` | - | Clearance cache associated with `grid`. |
| `startAnchor` | `GridCoord` | - | Start bottom-left anchor coordinate. |
| `goalAnchor` | `GridCoord` | - | Goal bottom-left anchor coordinate. |
| `footprintSize` | `int` | - | Unit square footprint size in cells (1 for 1x1, 2 for 2x2). |
| `resultPath` | `List<GridCoord>` | - | Caller-owned list populated with anchor coordinates. |

- **Returns:** `bool` — True if a valid path was found; otherwise false.

---

_Defined in `Runtime/Pathfinding/FlowField.cs`_

### `public sealed class FlowField`

Stores precomputed Dijkstra integration costs and normalized 2D movement directions for a target cell.

**Properties**

#### `public int Width { get; private set; }` _(Property)_

Gets the grid width associated with this flow field.

- **Type:** `int`

#### `public int Height { get; private set; }` _(Property)_

Gets the grid height associated with this flow field.

- **Type:** `int`

#### `public int GridVersion { get; private set; }` _(Property)_

Gets the `IGridMap.Version` snapshot from when this flow field was generated.

- **Type:** `int`

#### `public int FootprintSize { get; private set; }` _(Property)_

Gets the discrete square footprint size (in cells) this flow field was built for.

- **Type:** `int`

#### `public GridCoord Target { get; private set; }` _(Property)_

Gets the target anchor cell coordinate for which this flow field was built.

- **Type:** `GridCoord`

**Constructors**

#### `public FlowField(int initialCapacity = 256)` _(Constructor)_

Initializes a new `FlowField` with an optional initial cell capacity.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `initialCapacity` | `int` | `256` | Initial buffer capacity in cells. |

**Methods**

#### `public int GetIntegrationCostByIndex(int index)` _(Method)_

Gets the integration distance cost for the specified flat cell index.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `index` | `int` | - | Flat cell index within bounds. |

- **Returns:** `int` — Integration cost, or `int.MaxValue` if unreachable.

#### `public bool IsReachable(int x, int y)` _(Method)_

Checks whether the specified grid anchor cell can reach `Target`.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `x` | `int` | - | Horizontal grid index. |
| `y` | `int` | - | Vertical grid index. |

- **Returns:** `bool` — True if in bounds and reachable; otherwise false.

#### `public Vector2 GetDirection(int x, int y)` _(Method)_

Gets the normalized XZ movement direction stored for the specified anchor cell.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `x` | `int` | - | Horizontal grid index. |
| `y` | `int` | - | Vertical grid index. |

- **Returns:** `Vector2` — Normalized direction vector (X, Z), or zero if out of bounds, target, or unreachable.

#### `public Vector2 SampleDirectionWorld(IGridMap grid, Vector3 worldPosition)` _(Method)_

Samples the discrete flow direction at a world-space unit center using the field's `FootprintSize`.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `grid` | `IGridMap` | - | Navigation grid used for coordinate conversion. |
| `worldPosition` | `Vector3` | - | World-space unit center position. |

- **Returns:** `Vector2` — Normalized direction vector (X, Z).

#### `public Vector2 SampleDirectionSmoothWorld(IGridMap grid, Vector3 worldPosition)` _(Method)_

Samples a bilinearly smoothed flow direction in open areas while falling back to corner-safe
discrete cell directions adjacent to obstacles or the target cell.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `grid` | `IGridMap` | - | Navigation grid used for coordinate conversion. |
| `worldPosition` | `Vector3` | - | World-space unit center position. |

- **Returns:** `Vector2` — Normalized direction vector (X, Z).

---

_Defined in `Runtime/Pathfinding/FlowFieldCache.cs`_

### `public sealed class FlowFieldCache`

Fixed-capacity zero-GC LRU cache of reusable `FlowField` instances keyed by
target anchor (or building footprint) and discrete unit footprint size.

**Properties**

#### `public int Capacity { get; }` _(Property)_

Gets the maximum number of distinct flow fields cached simultaneously.

- **Type:** `int`

#### `public int CacheHits { get; private set; }` _(Property)_

Gets the cumulative number of up-to-date cache hits.

- **Type:** `int`

#### `public int CacheMisses { get; private set; }` _(Property)_

Gets the cumulative number of cache misses or stale grid rebuilds.

- **Type:** `int`

**Constructors**

#### `public FlowFieldCache(int maxCachedFields = 16, int initialCellCapacity = 256)` _(Constructor)_

Initializes a new `FlowFieldCache`.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `maxCachedFields` | `int` | `16` | Maximum number of pooled flow fields (e.g. 16). |
| `initialCellCapacity` | `int` | `256` | Initial cell capacity for the internal generator. |

**Methods**

#### `public bool TryGetOrBuild(IGridMap grid, ClearanceMap clearance, GridCoord targetAnchor, int footprintSize, out FlowField flowField)` _(Method)_

Retrieves an up-to-date cached `FlowField` for a single target anchor or generates one in place.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `grid` | `IGridMap` | - | Navigation grid. |
| `clearance` | `ClearanceMap` | - | Clearance cache required when `footprintSize` is greater than 1. |
| `targetAnchor` | `GridCoord` | - | Target bottom-left anchor cell. |
| `footprintSize` | `int` | - | Discrete square footprint size in cells (1 for 1x1, 2 for 2x2). |
| `flowField` | `out FlowField` | - | Resolved up-to-date flow field if generation succeeded. |

- **Returns:** `bool` — True if a valid flow field was obtained; otherwise false.

#### `public bool TryGetOrBuildForFootprint(IGridMap grid, ClearanceMap clearance, GridCoord buildingMinCell, int buildingSizeX, int buildingSizeY, int unitFootprintSize, out FlowField flowField)` _(Method)_

Retrieves an up-to-date cached multi-source perimeter `FlowField` around a rectangular building footprint
so attacking units approach the nearest accessible wall face from any direction.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `grid` | `IGridMap` | - | Navigation grid. |
| `clearance` | `ClearanceMap` | - | Clearance cache required when `unitFootprintSize` is greater than 1. |
| `buildingMinCell` | `GridCoord` | - | Bottom-left grid coordinate of the building footprint. |
| `buildingSizeX` | `int` | - | Building width in cells. |
| `buildingSizeY` | `int` | - | Building height in cells. |
| `unitFootprintSize` | `int` | - | Attacker unit square footprint size in cells. |
| `flowField` | `out FlowField` | - | Resolved perimeter flow field. |

- **Returns:** `bool` — True if at least one perimeter cell is reachable; otherwise false.

#### `public void Clear()` _(Method)_

Invalidates all cached entries while keeping their underlying `FlowField` buffers pooled.

---

_Defined in `Runtime/Pathfinding/FlowFieldGenerator.cs`_

### `public sealed class FlowFieldGenerator`

Generates weighted Dijkstra integration fields and corner-safe directional flow fields
for single-target and multi-target (building perimeter) queries across 1x1 and KxK footprints.

**Constructors**

#### `public FlowFieldGenerator(int initialCapacity = 256)` _(Constructor)_

Initializes a new `FlowFieldGenerator` pre-allocated for the given cell capacity.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `initialCapacity` | `int` | `256` | Initial grid cell capacity. |

**Methods**

#### `public bool Generate(IGridMap grid, GridCoord target, FlowField output)` _(Method)_

Populates `output` for a standard 1x1 cell unit toward `target`.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `grid` | `IGridMap` | - | Navigation grid. |
| `target` | `GridCoord` | - | Target cell coordinate. |
| `output` | `FlowField` | - | Reusable `FlowField` instance to populate. |

- **Returns:** `bool` — True if the target is valid and the field was generated; otherwise false.

#### `public bool Generate(IGridMap grid, ClearanceMap clearance, GridCoord targetAnchor, int footprintSize, FlowField output)` _(Method)_

Populates `output` for a unit with discrete square `footprintSize`
using `clearance` so narrow gaps are avoided.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `grid` | `IGridMap` | - | Navigation grid. |
| `clearance` | `ClearanceMap` | - | Clearance cache associated with `grid`. |
| `targetAnchor` | `GridCoord` | - | Target bottom-left anchor coordinate. |
| `footprintSize` | `int` | - | Unit square footprint size in cells (1 for 1x1, 2 for 2x2, etc.). |
| `output` | `FlowField` | - | Reusable `FlowField` instance to populate. |

- **Returns:** `bool` — True if the target anchor accommodates the footprint and the field was generated.

#### `public bool GenerateMultiTarget(IGridMap grid, ClearanceMap clearance, ReadOnlySpan<GridCoord> targetAnchors, int footprintSize, FlowField output)` _(Method)_

Populates `output` using multiple simultaneous zero-cost target anchors
(e.g. every traversable cell around a building perimeter) so approaching units converge on the nearest face.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `grid` | `IGridMap` | - | Navigation grid. |
| `clearance` | `ClearanceMap` | - | Clearance cache (required when `footprintSize` is greater than 1). |
| `targetAnchors` | `ReadOnlySpan<GridCoord>` | - | Span of candidate target anchors seeded at zero integration cost. |
| `footprintSize` | `int` | - | Unit square footprint size in cells (1 for 1x1, 2 for 2x2). |
| `output` | `FlowField` | - | Reusable `FlowField` instance to populate. |

- **Returns:** `bool` — True if at least one anchor was traversable and the field was generated; otherwise false.

---

_Defined in `Runtime/Pathfinding/IndexMinHeap.cs`_

### `public sealed class IndexMinHeap`

Zero-allocation binary min-heap keyed by unique integer cell indices, supporting O(log N) priority decreases.

**Properties**

#### `public int Count { get; }` _(Property)_

Gets the number of elements currently stored in the heap.

- **Type:** `int`

#### `public int Capacity { get; }` _(Property)_

Gets the maximum item index capacity supported without reallocation.

- **Type:** `int`

**Constructors**

#### `public IndexMinHeap(int capacity)` _(Constructor)_

Initializes a new `IndexMinHeap` with the specified fixed index capacity.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `capacity` | `int` | - | Maximum number of distinct indices (typically grid cell count). |

**Methods**

#### `public void EnsureCapacity(int requiredCapacity)` _(Method)_

Ensures the heap can index up to the requested capacity, reallocating only when growing.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `requiredCapacity` | `int` | - | Minimum required capacity. |

#### `public void Clear()` _(Method)_

Clears all active elements from the heap in O(Count) time.

#### `public void PushOrDecrease(int itemIndex, int priority)` _(Method)_

Inserts a new item or lowers its priority if it is already present with a higher priority value.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `itemIndex` | `int` | - | Unique item index within [0, Capacity). |
| `priority` | `int` | - | Priority value (smaller values pop first). |

#### `public bool TryPop(out int itemIndex, out int priority)` _(Method)_

Removes and outputs the item with the minimum priority.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `itemIndex` | `out int` | - | Popped item index. |
| `priority` | `out int` | - | Priority of the popped item. |

- **Returns:** `bool` — True if an item was popped; false if the heap is empty.

---

_Defined in `Runtime/Pathfinding/PathSmoother.cs`_

### `public static class PathSmoother`

Zero-allocation Line-of-Sight string pulling smoother for A* grid paths,
supporting corner-safe Supercover DDA traversal, multi-cell (KxK) clearances, and weighted terrain costs.

**Methods**

#### `public static void SmoothInPlace(IGridMap grid, List<GridCoord> path, bool respectTraversalCosts = true)` _(Method)_

Simplifies a 1x1 A* path in-place by removing redundant intermediate waypoints with clear line of sight.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `grid` | `IGridMap` | - | Navigation grid. |
| `path` | `List<GridCoord>` | - | Path list to compact in-place. |
| `respectTraversalCosts` | `bool` | `true` | When true, line-of-sight will not cut across cells more expensive than the segment endpoints. |

#### `public static void SmoothInPlace(IGridMap grid, ClearanceMap clearance, List<GridCoord> path, int footprintSize, bool respectTraversalCosts = true)` _(Method)_

Simplifies a multi-cell (KxK) A* anchor path in-place using `ClearanceMap`.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `grid` | `IGridMap` | - | Navigation grid. |
| `clearance` | `ClearanceMap` | - | Clearance cache associated with `grid`. |
| `path` | `List<GridCoord>` | - | Anchor path list to compact in-place. |
| `footprintSize` | `int` | - | Discrete square unit footprint size in cells (1 for 1x1, 2 for 2x2). |
| `respectTraversalCosts` | `bool` | `true` | When true, line-of-sight will not cut across cells more expensive than the segment endpoints. |

#### `public static bool HasLineOfSight(IGridMap grid, ClearanceMap clearance, GridCoord from, GridCoord to, int footprintSize = 1, bool respectTraversalCosts = true)` _(Method)_

Checks whether an unobstructed, corner-safe straight line exists between `from` and `to`.

| Parameter | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `grid` | `IGridMap` | - | Navigation grid. |
| `clearance` | `ClearanceMap` | - | Optional clearance cache (required when `footprintSize` is greater than 1). |
| `from` | `GridCoord` | - | Start anchor coordinate. |
| `to` | `GridCoord` | - | End anchor coordinate. |
| `footprintSize` | `int` | `1` | Square unit footprint size in cells. |
| `respectTraversalCosts` | `bool` | `true` | When true, rejects cells with cost higher than both endpoints. |

- **Returns:** `bool` — True if the segment is completely traversable without clipping corners.

---
