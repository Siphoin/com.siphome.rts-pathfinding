using System;
using System.Collections.Generic;
using Siphome.RtsPathfinding.Avoidance;
using Siphome.RtsPathfinding.Components;
using Siphome.RtsPathfinding.Grid;
using Siphome.RtsPathfinding.Pathfinding;
using UnityEngine;

namespace Siphome.RtsPathfinding
{
    /// <summary>
    /// MonoBehaviour simulation host bridging <see cref="GridMap"/>, <see cref="ClearanceMap"/>,
    /// <see cref="FlowFieldCache"/>, <see cref="CrowdSimulator"/>, and prefab bridge components
    /// with WC3-style rank-and-file formations, line-of-sight hybrid steering, multi-squad orders, and building approach.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class RtsCrowdWorld : MonoBehaviour
    {
        private enum AgentOrderType : byte
        {
            None = 0,
            MoveToPoint = 1,
            SurroundAgent = 2,
            ApproachFootprint = 3
        }

        private struct AgentOrder
        {
            public AgentOrderType Type;
            public int FootprintSize;
            public int OrderGroupId;
            public GridCoord TargetAnchor;
            public Vector2 TargetWorldPlanar;
            public Vector2 FormationFacing;
            public float StopRadius;
            public int TargetAgentId;
            public int TargetSizeX;
            public int TargetSizeY;
            public Vector2 TargetAabbMin;
            public Vector2 TargetAabbMax;
            public float AttackRange;
            public FlowField FlowField;
        }

        private static RtsCrowdWorld _current;

        [Header("Baked Map (Optional)")]
        [SerializeField]
        private NavigationMapAsset _bakedMap;

        [Header("Grid Layout (Fallback When Baked Map Is Null)")]
        [SerializeField, Min(4)]
        private int _gridWidth = 48;

        [SerializeField, Min(4)]
        private int _gridHeight = 48;

        [SerializeField, Min(0.25f)]
        private float _cellSize = 0.5f;

        [SerializeField]
        private Vector3 _origin = new Vector3(-12f, 0f, -12f);

        [Header("Unit Scale, Cache & Formation")]
        [SerializeField, Range(1, 4)]
        private int _unitFootprintSize = 2;

        [SerializeField, Range(4, 64)]
        private int _maxCachedFlowFields = 16;

        [SerializeField, Min(0.1f)]
        private float _spatialHashCellSize = 2f;

        [SerializeField, Min(0.05f)]
        private float _slotStopRadius = 0.20f;

        [SerializeField, Min(2.1f)]
        private float _formationSpacingMultiplier = 2.8f;

        [SerializeField, Min(0.05f)]
        private float _settleWaitSeconds = 0.15f;

        [SerializeField, Min(0.05f)]
        private float _surroundMeleeMargin = 0.22f;

        [SerializeField, Min(0.5f)]
        private float _surroundOrbitRadius = 3.2f;

        [SerializeField, Min(0.2f)]
        private float _surroundOrbitTimeout = 1.25f;

        [SerializeField]
        private CrowdAvoidanceSettings _avoidanceSettings = new CrowdAvoidanceSettings();

        private readonly List<RtsAgentComponent> _agentComponents = new List<RtsAgentComponent>(128);
        private readonly List<IRtsDynamicFootprint> _dynamicFootprints = new List<IRtsDynamicFootprint>(64);

        private GridMap _grid;
        private ClearanceMap _clearanceMap;
        private FlowFieldCache _flowFieldCache;
        private CrowdSimulator _simulator;

        private AgentOrder[] _orders = new AgentOrder[128];
        private float[] _settledBlockTimers = new float[128];
        private sbyte[] _orbitSignById = new sbyte[128];
        private int[] _formationScratchIds = new int[128];
        private float[] _formationFrontScores = new float[128];
        private float[] _formationRightScores = new float[128];
        private int _nextOrderGroupId = 1;

        private bool _initialized;
        private bool _hasDebugTarget;
        private GridCoord _lastDebugTarget;
        private FlowField _lastDebugFlowField;
        private int _lastDebugFootprintSize = 1;
        private int _lastSurroundTargetId = -1;

        /// <summary>
        /// Gets the currently active <see cref="RtsCrowdWorld"/> instance for prefabs spawned without explicit injection.
        /// </summary>
        public static RtsCrowdWorld Current => _current;

        /// <summary>
        /// Gets the underlying navigation grid.
        /// </summary>
        public IGridMap Grid => _grid;

        /// <summary>
        /// Gets the optional baked navigation map asset assigned to this world.
        /// </summary>
        public NavigationMapAsset BakedMap => _bakedMap;

        /// <summary>
        /// Gets the cached clearance map for multi-cell footprints.
        /// </summary>
        public ClearanceMap Clearance => _clearanceMap;

        /// <summary>
        /// Gets the pooled LRU flow field cache shared across all squads.
        /// </summary>
        public FlowFieldCache FlowFieldCache => _flowFieldCache;

        /// <summary>
        /// Gets the active crowd simulator.
        /// </summary>
        public CrowdSimulator Simulator => _simulator;

        /// <summary>
        /// Gets the most recently issued flow field (used for gizmo/telemetry inspection).
        /// </summary>
        public FlowField CurrentFlowField => _lastDebugFlowField;

        /// <summary>
        /// Gets a value indicating whether at least one flow field order has been issued.
        /// </summary>
        public bool HasActiveTarget => _hasDebugTarget && _lastDebugFlowField != null;

        /// <summary>
        /// Gets the anchor coordinate of the most recently issued order.
        /// </summary>
        public GridCoord CurrentTarget => _lastDebugTarget;

        /// <summary>
        /// Gets the default discrete square footprint size in cells.
        /// </summary>
        public int UnitFootprintSize => _lastDebugFlowField != null ? _lastDebugFootprintSize : _unitFootprintSize;

        /// <summary>
        /// Gets the stop radius around a formation slot where agents settle.
        /// </summary>
        public float AgentStopRadius => _slotStopRadius;

        /// <summary>
        /// Gets the identifier of the most recently targeted surround agent, or -1 if none.
        /// </summary>
        public int SurroundTargetAgentId => _lastSurroundTargetId;

        private void Awake()
        {
            _current = this;
            EnsureInitialized();
        }

        private void OnDestroy()
        {
            if (_current == this)
            {
                _current = null;
            }
        }

        private void FixedUpdate()
        {
            if (!_initialized)
            {
                return;
            }

            int footprintCount = _dynamicFootprints.Count;
            for (int i = 0; i < footprintCount; i++)
            {
                _dynamicFootprints[i].SyncIfTransformMoved();
            }

            _clearanceMap.EnsureUpToDate(_grid);

            float dt = Time.fixedDeltaTime;
            UpdateAgentOrders(dt);
            _simulator.Step(_grid, dt);
        }

        private void LateUpdate()
        {
            if (!_initialized || _agentComponents.Count == 0)
            {
                return;
            }

            float dt = Time.deltaTime;
            int count = _agentComponents.Count;
            for (int i = 0; i < count; i++)
            {
                RtsAgentComponent component = _agentComponents[i];
                int agentId = component.AgentId;
                if (agentId < 0 || !_simulator.IsValidAgent(agentId))
                {
                    continue;
                }

                CrowdAgent agent = _simulator.GetAgent(agentId);
                float groundY = _grid.SampleHeightWorld(agent.Position.x, agent.Position.y);
                component.SyncFromSimulation(agent, groundY, dt);
            }
        }

        /// <summary>
        /// Ensures internal pure C# simulation subsystems are constructed.
        /// </summary>
        public void EnsureInitialized()
        {
            if (_initialized)
            {
                return;
            }

            _grid = _bakedMap != null && _bakedMap.HasValidData
                ? _bakedMap.CreateGridMap()
                : new GridMap(_gridWidth, _gridHeight, _cellSize, _origin);

            _clearanceMap = new ClearanceMap();
            _clearanceMap.EnsureUpToDate(_grid);
            _flowFieldCache = new FlowFieldCache(_maxCachedFlowFields, _grid.CellCount);
            _simulator = new CrowdSimulator(_avoidanceSettings, _spatialHashCellSize, 128);
            _initialized = true;
        }

        /// <summary>
        /// Checks whether a building footprint of <paramref name="sizeX"/> by <paramref name="sizeY"/> cells
        /// fits inside grid bounds with every cell currently walkable.
        /// </summary>
        /// <param name="minCell">Bottom-left grid coordinate.</param>
        /// <param name="sizeX">Building width in cells.</param>
        /// <param name="sizeY">Building height in cells.</param>
        /// <returns>True if placement is valid; otherwise false.</returns>
        public bool CanPlaceBuilding(GridCoord minCell, int sizeX, int sizeY)
        {
            EnsureInitialized();
            if (sizeX <= 0 || sizeY <= 0)
            {
                return false;
            }

            for (int y = minCell.Y; y < minCell.Y + sizeY; y++)
            {
                for (int x = minCell.X; x < minCell.X + sizeX; x++)
                {
                    if (!_grid.IsWalkable(x, y))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        /// <summary>
        /// Checks whether a building footprint fits on walkable cells and optionally verifies no agents occupy the site.
        /// </summary>
        /// <param name="minCell">Bottom-left grid coordinate.</param>
        /// <param name="sizeX">Building width in cells.</param>
        /// <param name="sizeY">Building height in cells.</param>
        /// <param name="checkOccupyingAgents">If true, rejects placement when any agent overlaps the footprint.</param>
        /// <param name="ignoreAgentId">Optional agent ID allowed on the site (e.g. the builder).</param>
        /// <returns>True if the site is clear for placement; otherwise false.</returns>
        public bool CanPlaceBuilding(
            GridCoord minCell,
            int sizeX,
            int sizeY,
            bool checkOccupyingAgents,
            int ignoreAgentId = -1)
        {
            if (!CanPlaceBuilding(minCell, sizeX, sizeY))
            {
                return false;
            }

            if (!checkOccupyingAgents)
            {
                return true;
            }

            GetFootprintAabb(minCell, sizeX, sizeY, out Vector2 aabbMin, out Vector2 aabbMax);
            Span<int> hit = stackalloc int[1];
            return _simulator.QueryAgentsInAabbRange(aabbMin, aabbMax, maxEdgeDistance: 0f, hit, excludeAgentId: ignoreAgentId) == 0;
        }

        /// <summary>
        /// Orders a single agent to approach a rectangular grid footprint (including an unbuilt blueprint site)
        /// within <paramref name="approachRange"/> of its outer edge.
        /// </summary>
        /// <param name="agentId">Builder or attacker agent identifier.</param>
        /// <param name="minCell">Bottom-left grid coordinate of the site.</param>
        /// <param name="sizeX">Site width in cells.</param>
        /// <param name="sizeY">Site height in cells.</param>
        /// <param name="approachRange">Desired stop distance outside the site's perimeter.</param>
        /// <returns>True if a valid approach order was assigned.</returns>
        public bool OrderApproachFootprint(int agentId, GridCoord minCell, int sizeX, int sizeY, float approachRange = 0.35f)
        {
            Span<int> single = stackalloc int[1];
            single[0] = agentId;
            return OrderApproachFootprint(single, minCell, sizeX, sizeY, approachRange);
        }

        /// <summary>
        /// Registers a new crowd agent at the given world position with an optional discrete footprint size.
        /// </summary>
        /// <param name="worldPosition">Initial world-space position.</param>
        /// <param name="radius">Collision radius.</param>
        /// <param name="maxSpeed">Maximum planar speed.</param>
        /// <param name="isKinematic">True if immovable by neighbors (e.g. target Hero).</param>
        /// <param name="footprintSize">Discrete footprint in cells (0 uses <see cref="RtsCrowdWorld"/> default).</param>
        /// <returns>Stable agent identifier.</returns>
        public int SpawnAgent(
            Vector3 worldPosition,
            float radius,
            float maxSpeed,
            bool isKinematic = false,
            int footprintSize = 0)
        {
            EnsureInitialized();
            int id = _simulator.AddAgent(new Vector2(worldPosition.x, worldPosition.z), radius, maxSpeed, isKinematic);
            EnsureAgentOrderCapacity(id);

            _orders[id] = new AgentOrder
            {
                Type = AgentOrderType.None,
                FootprintSize = footprintSize > 0 ? footprintSize : _unitFootprintSize,
                TargetAgentId = -1
            };
            _settledBlockTimers[id] = 0f;
            _orbitSignById[id] = 0;
            return id;
        }

        /// <summary>
        /// Removes an agent from the simulation and clears its order state.
        /// </summary>
        /// <param name="agentId">Agent identifier returned by <see cref="SpawnAgent"/>.</param>
        /// <returns>True if removed; otherwise false.</returns>
        public bool RemoveAgent(int agentId)
        {
            if (!_initialized)
            {
                return false;
            }

            if ((uint)agentId < (uint)_orders.Length)
            {
                _orders[agentId] = default;
                _orders[agentId].TargetAgentId = -1;
            }

            return _simulator.RemoveAgent(agentId);
        }

        /// <summary>
        /// Orders a single agent to move to <paramref name="worldPosition"/> using its own discrete footprint.
        /// </summary>
        /// <param name="agentId">Agent identifier.</param>
        /// <param name="worldPosition">Destination in world space.</param>
        /// <returns>True if a valid path order was assigned.</returns>
        public bool OrderMove(int agentId, Vector3 worldPosition)
        {
            Span<int> single = stackalloc int[1];
            single[0] = agentId;
            return OrderMove(single, worldPosition);
        }

        /// <summary>
        /// Orders a squad of agents to move in a WC3-style rank-and-file box formation to <paramref name="worldPosition"/>,
        /// preserving relative unit positions and aligning uniform facing on arrival.
        /// </summary>
        /// <param name="agentIds">Agent identifiers belonging to this squad order.</param>
        /// <param name="worldPosition">Destination center in world space.</param>
        /// <returns>True if at least one agent received a valid move order.</returns>
        public bool OrderMove(ReadOnlySpan<int> agentIds, Vector3 worldPosition)
        {
            EnsureInitialized();
            if (agentIds.Length == 0)
            {
                return false;
            }

            _clearanceMap.EnsureUpToDate(_grid);
            EnsureFormationScratchCapacity(agentIds.Length);

            int validCount = 0;
            Vector2 centroid = Vector2.zero;
            float maxRadius = 0.25f;

            for (int i = 0; i < agentIds.Length; i++)
            {
                int id = agentIds[i];
                if (!_simulator.IsValidAgent(id))
                {
                    continue;
                }

                CrowdAgent ag = _simulator.GetAgent(id);
                if (ag.IsKinematic)
                {
                    continue;
                }

                _formationScratchIds[validCount++] = id;
                centroid += ag.Position;
                if (ag.Radius > maxRadius)
                {
                    maxRadius = ag.Radius;
                }
            }

            if (validCount == 0)
            {
                return false;
            }

            centroid /= validCount;
            Vector2 rawTarget2D = new Vector2(worldPosition.x, worldPosition.z);
            Vector2 march = rawTarget2D - centroid;
            Vector2 marchDir = march.sqrMagnitude > 1e-4f ? march.normalized : Vector2.up;
            Vector2 rightDir = new Vector2(marchDir.y, -marchDir.x);

            if (validCount > 1)
            {
                for (int i = 0; i < validCount; i++)
                {
                    Vector2 rel = _simulator.GetAgent(_formationScratchIds[i]).Position - centroid;
                    _formationFrontScores[i] = Vector2.Dot(rel, marchDir);
                    _formationRightScores[i] = Vector2.Dot(rel, rightDir);
                }

                // Sort front-to-back first so front units take front rows without crossing paths.
                for (int i = 1; i < validCount; i++)
                {
                    int keyId = _formationScratchIds[i];
                    float keyFront = _formationFrontScores[i];
                    float keyRight = _formationRightScores[i];
                    int j = i - 1;
                    while (j >= 0 && _formationFrontScores[j] < keyFront)
                    {
                        _formationScratchIds[j + 1] = _formationScratchIds[j];
                        _formationFrontScores[j + 1] = _formationFrontScores[j];
                        _formationRightScores[j + 1] = _formationRightScores[j];
                        j--;
                    }

                    _formationScratchIds[j + 1] = keyId;
                    _formationFrontScores[j + 1] = keyFront;
                    _formationRightScores[j + 1] = keyRight;
                }
            }

            int cols = validCount == 1 ? 1 : Mathf.Clamp(Mathf.CeilToInt(Mathf.Sqrt(validCount * 1.5f)), 1, validCount);
            int rows = (validCount + cols - 1) / cols;
            float spacing = Mathf.Max(maxRadius * _formationSpacingMultiplier, _grid.CellSize * 1.4f);

            if (validCount > 1)
            {
                // Within each row, sort left-to-right so left flank units take left slots.
                for (int rowStart = 0; rowStart < validCount; rowStart += cols)
                {
                    int rowEnd = Math.Min(validCount, rowStart + cols);
                    for (int i = rowStart + 1; i < rowEnd; i++)
                    {
                        int keyId = _formationScratchIds[i];
                        float keyRight = _formationRightScores[i];
                        int j = i - 1;
                        while (j >= rowStart && _formationRightScores[j] > keyRight)
                        {
                            _formationScratchIds[j + 1] = _formationScratchIds[j];
                            _formationRightScores[j + 1] = _formationRightScores[j];
                            j--;
                        }

                        _formationScratchIds[j + 1] = keyId;
                        _formationRightScores[j + 1] = keyRight;
                    }
                }
            }

            int groupId = NextOrderGroupId();
            bool anyAssigned = false;

            for (int i = 0; i < validCount; i++)
            {
                int id = _formationScratchIds[i];
                int footprint = _orders[id].FootprintSize > 0 ? _orders[id].FootprintSize : _unitFootprintSize;

                Vector3 slotRequestWorld;
                if (validCount == 1)
                {
                    slotRequestWorld = worldPosition;
                }
                else
                {
                    int row = i / cols;
                    int col = i - row * cols;
                    int rowSize = row == rows - 1 ? validCount - row * cols : cols;
                    float colCenter = (rowSize - 1) * 0.5f;
                    float rowCenter = (rows - 1) * 0.5f;

                    Vector2 offset = rightDir * ((col - colCenter) * spacing) - marchDir * ((row - rowCenter) * spacing);
                    Vector2 slotPlanar = rawTarget2D + offset;
                    slotRequestWorld = new Vector3(slotPlanar.x, 0f, slotPlanar.y);
                }

                GridCoord requestedAnchor = WorldToAnchor(slotRequestWorld, footprint);
                bool snappedToFallback = false;
                if (!TryFindNearestTraversable(requestedAnchor, footprint, 8, out GridCoord resolvedAnchor))
                {
                    GridCoord centerRequested = WorldToAnchor(worldPosition, footprint);
                    if (!TryFindNearestTraversable(centerRequested, footprint, 8, out resolvedAnchor))
                    {
                        continue;
                    }

                    snappedToFallback = true;
                }
                else if (requestedAnchor != resolvedAnchor)
                {
                    snappedToFallback = true;
                }

                if (!_flowFieldCache.TryGetOrBuild(_grid, _clearanceMap, resolvedAnchor, footprint, out FlowField field))
                {
                    continue;
                }

                Vector2 finalSlotPlanar;
                if (validCount == 1 && !snappedToFallback)
                {
                    finalSlotPlanar = rawTarget2D;
                }
                else if (!snappedToFallback)
                {
                    finalSlotPlanar = new Vector2(slotRequestWorld.x, slotRequestWorld.z);
                }
                else
                {
                    Vector3 anchorWorld = AnchorToWorldCenter(resolvedAnchor, footprint);
                    finalSlotPlanar = new Vector2(anchorWorld.x, anchorWorld.z);
                }

                _orders[id] = new AgentOrder
                {
                    Type = AgentOrderType.MoveToPoint,
                    FootprintSize = footprint,
                    OrderGroupId = groupId,
                    TargetAnchor = resolvedAnchor,
                    TargetWorldPlanar = finalSlotPlanar,
                    FormationFacing = marchDir,
                    StopRadius = _slotStopRadius,
                    TargetAgentId = -1,
                    FlowField = field
                };

                _simulator.SetOrderGroupId(id, groupId);
                _simulator.SetDesiredFacing(id, marchDir);
                _simulator.SetSettled(id, false);
                _settledBlockTimers[id] = 0f;
                _orbitSignById[id] = 0;

                _lastDebugFlowField = field;
                _lastDebugTarget = resolvedAnchor;
                _lastDebugFootprintSize = footprint;
                _hasDebugTarget = true;
                _lastSurroundTargetId = -1;
                anyAssigned = true;
            }

            return anyAssigned;
        }

        /// <summary>
        /// Orders a single agent to surround <paramref name="targetAgentId"/> in a 360-degree melee ring.
        /// </summary>
        /// <param name="agentId">Attacker agent identifier.</param>
        /// <param name="targetAgentId">Target agent identifier.</param>
        /// <returns>True if surround steering started.</returns>
        public bool OrderSurround(int agentId, int targetAgentId)
        {
            Span<int> single = stackalloc int[1];
            single[0] = agentId;
            return OrderSurround(single, targetAgentId);
        }

        /// <summary>
        /// Orders a squad of agents to surround <paramref name="targetAgentId"/> in a 360-degree melee ring.
        /// </summary>
        /// <param name="agentIds">Squad agent identifiers.</param>
        /// <param name="targetAgentId">Target agent identifier.</param>
        /// <returns>True if at least one agent received a valid surround order.</returns>
        public bool OrderSurround(ReadOnlySpan<int> agentIds, int targetAgentId)
        {
            EnsureInitialized();
            if (agentIds.Length == 0 || !_simulator.IsValidAgent(targetAgentId))
            {
                return false;
            }

            _clearanceMap.EnsureUpToDate(_grid);
            CrowdAgent target = _simulator.GetAgent(targetAgentId);
            Vector3 targetPos3 = new Vector3(target.Position.x, 0f, target.Position.y);
            int groupId = NextOrderGroupId();
            bool anyAssigned = false;

            for (int i = 0; i < agentIds.Length; i++)
            {
                int id = agentIds[i];
                if (id == targetAgentId || !_simulator.IsValidAgent(id) || _simulator.GetAgent(id).IsKinematic)
                {
                    continue;
                }

                int footprint = _orders[id].FootprintSize > 0 ? _orders[id].FootprintSize : _unitFootprintSize;
                GridCoord requested = WorldToAnchor(targetPos3, footprint);
                if (!TryFindNearestTraversable(requested, footprint, 8, out GridCoord resolvedAnchor))
                {
                    continue;
                }

                if (!_flowFieldCache.TryGetOrBuild(_grid, _clearanceMap, resolvedAnchor, footprint, out FlowField field))
                {
                    continue;
                }

                _orders[id] = new AgentOrder
                {
                    Type = AgentOrderType.SurroundAgent,
                    FootprintSize = footprint,
                    OrderGroupId = groupId,
                    TargetAnchor = resolvedAnchor,
                    TargetWorldPlanar = target.Position,
                    FormationFacing = Vector2.zero,
                    TargetAgentId = targetAgentId,
                    FlowField = field
                };

                _simulator.SetOrderGroupId(id, groupId);
                _simulator.SetDesiredFacing(id, Vector2.zero);
                _simulator.SetSettled(id, false);
                _settledBlockTimers[id] = 0f;
                _orbitSignById[id] = 0;

                _lastDebugFlowField = field;
                _lastDebugTarget = resolvedAnchor;
                _lastDebugFootprintSize = footprint;
                _hasDebugTarget = true;
                _lastSurroundTargetId = targetAgentId;
                anyAssigned = true;
            }

            return anyAssigned;
        }

        /// <summary>
        /// Orders a single agent to approach an attackable <see cref="RtsBuildingComponent"/> within <paramref name="attackRange"/>.
        /// </summary>
        /// <param name="agentId">Attacker agent identifier.</param>
        /// <param name="building">Target building component.</param>
        /// <param name="attackRange">Attack distance from the building's outer wall.</param>
        /// <returns>True if the building is targetable and a valid approach order was assigned.</returns>
        public bool OrderApproachBuilding(int agentId, RtsBuildingComponent building, float attackRange = 0.35f)
        {
            Span<int> single = stackalloc int[1];
            single[0] = agentId;
            return OrderApproachBuilding(single, building, attackRange);
        }

        /// <summary>
        /// Orders a squad to approach and surround an attackable <see cref="RtsBuildingComponent"/> within <paramref name="attackRange"/>.
        /// </summary>
        /// <param name="agentIds">Squad agent identifiers.</param>
        /// <param name="building">Target building component.</param>
        /// <param name="attackRange">Attack distance from the building's outer wall.</param>
        /// <returns>True if the building is targetable and at least one agent received the order.</returns>
        public bool OrderApproachBuilding(ReadOnlySpan<int> agentIds, RtsBuildingComponent building, float attackRange = 0.35f)
        {
            EnsureInitialized();
            if (building == null || !building.IsTargetable)
            {
                return false;
            }

            GridCoord minCell = building.ComputeMinCell(_grid);
            return OrderApproachFootprint(agentIds, minCell, building.SizeX, building.SizeY, attackRange);
        }

        /// <summary>
        /// Orders a single agent to approach an <see cref="RtsObstacleComponent"/> within <paramref name="attackRange"/>.
        /// </summary>
        /// <param name="agentId">Attacker agent identifier.</param>
        /// <param name="obstacle">Target obstacle component.</param>
        /// <param name="attackRange">Attack distance from the outer wall.</param>
        /// <returns>True if a valid approach order was assigned.</returns>
        public bool OrderApproachObstacle(int agentId, RtsObstacleComponent obstacle, float attackRange = 0.35f)
        {
            Span<int> single = stackalloc int[1];
            single[0] = agentId;
            return OrderApproachObstacle(single, obstacle, attackRange);
        }

        /// <summary>
        /// Orders a squad to approach an <see cref="RtsObstacleComponent"/> within <paramref name="attackRange"/>.
        /// </summary>
        /// <param name="agentIds">Squad agent identifiers.</param>
        /// <param name="obstacle">Target obstacle component.</param>
        /// <param name="attackRange">Attack distance from the outer wall.</param>
        /// <returns>True if at least one agent received a valid approach order.</returns>
        public bool OrderApproachObstacle(ReadOnlySpan<int> agentIds, RtsObstacleComponent obstacle, float attackRange = 0.35f)
        {
            EnsureInitialized();
            if (obstacle == null)
            {
                return false;
            }

            GridCoord minCell = obstacle.ComputeMinCell(_grid);
            return OrderApproachFootprint(agentIds, minCell, obstacle.SizeX, obstacle.SizeY, attackRange);
        }

        /// <summary>
        /// Orders a squad to approach a rectangular blocked footprint on any accessible side within <paramref name="attackRange"/>.
        /// </summary>
        /// <param name="agentIds">Squad agent identifiers.</param>
        /// <param name="minCell">Bottom-left grid coordinate of the target structure.</param>
        /// <param name="sizeX">Structure width in cells.</param>
        /// <param name="sizeY">Structure height in cells.</param>
        /// <param name="attackRange">Desired stop distance from the structure's world AABB.</param>
        /// <returns>True if at least one agent received a valid approach order.</returns>
        public bool OrderApproachFootprint(
            ReadOnlySpan<int> agentIds,
            GridCoord minCell,
            int sizeX,
            int sizeY,
            float attackRange = 0.35f)
        {
            EnsureInitialized();
            if (agentIds.Length == 0 || sizeX <= 0 || sizeY <= 0)
            {
                return false;
            }

            _clearanceMap.EnsureUpToDate(_grid);
            int groupId = NextOrderGroupId();
            bool anyAssigned = false;

            Vector2 aabbMin = new Vector2(_grid.Origin.x + minCell.X * _grid.CellSize, _grid.Origin.z + minCell.Y * _grid.CellSize);
            Vector2 aabbMax = aabbMin + new Vector2(sizeX * _grid.CellSize, sizeY * _grid.CellSize);
            float clampedRange = Mathf.Max(0.05f, attackRange);

            for (int i = 0; i < agentIds.Length; i++)
            {
                int id = agentIds[i];
                if (!_simulator.IsValidAgent(id) || _simulator.GetAgent(id).IsKinematic)
                {
                    continue;
                }

                int footprint = _orders[id].FootprintSize > 0 ? _orders[id].FootprintSize : _unitFootprintSize;
                if (!_flowFieldCache.TryGetOrBuildForFootprint(_grid, _clearanceMap, minCell, sizeX, sizeY, footprint, out FlowField field))
                {
                    continue;
                }

                _orders[id] = new AgentOrder
                {
                    Type = AgentOrderType.ApproachFootprint,
                    FootprintSize = footprint,
                    OrderGroupId = groupId,
                    TargetAnchor = minCell,
                    TargetSizeX = sizeX,
                    TargetSizeY = sizeY,
                    TargetAabbMin = aabbMin,
                    TargetAabbMax = aabbMax,
                    AttackRange = clampedRange,
                    FormationFacing = Vector2.zero,
                    TargetAgentId = -1,
                    FlowField = field
                };

                _simulator.SetOrderGroupId(id, groupId);
                _simulator.SetDesiredFacing(id, Vector2.zero);
                _simulator.SetSettled(id, false);
                _settledBlockTimers[id] = 0f;
                _orbitSignById[id] = 0;

                _lastDebugFlowField = field;
                _lastDebugTarget = minCell;
                _lastDebugFootprintSize = footprint;
                _hasDebugTarget = true;
                _lastSurroundTargetId = -1;
                anyAssigned = true;
            }

            return anyAssigned;
        }

        /// <summary>
        /// Stops a single agent and clears its active order.
        /// </summary>
        /// <param name="agentId">Agent identifier.</param>
        public void OrderStop(int agentId)
        {
            Span<int> single = stackalloc int[1];
            single[0] = agentId;
            OrderStop(single);
        }

        /// <summary>
        /// Stops all specified agents and clears their active orders.
        /// </summary>
        /// <param name="agentIds">Agent identifiers to stop.</param>
        public void OrderStop(ReadOnlySpan<int> agentIds)
        {
            if (!_initialized)
            {
                return;
            }

            for (int i = 0; i < agentIds.Length; i++)
            {
                int id = agentIds[i];
                if (!_simulator.IsValidAgent(id))
                {
                    continue;
                }

                _orders[id].Type = AgentOrderType.None;
                _orders[id].FlowField = null;
                _orders[id].TargetAgentId = -1;
                _settledBlockTimers[id] = 0f;
                _orbitSignById[id] = 0;
                _simulator.SetDesiredFacing(id, Vector2.zero);
                _simulator.SetSettled(id, true);
            }
        }

        /// <summary>
        /// Convenience method commanding all non-kinematic agents to move to <paramref name="worldPosition"/> in formation.
        /// </summary>
        /// <param name="worldPosition">Desired world-space destination.</param>
        /// <returns>True if at least one agent received a valid move order.</returns>
        public bool SetMoveTarget(Vector3 worldPosition)
        {
            EnsureInitialized();
            int count = _simulator.ActiveCount;
            if (count == 0)
            {
                return false;
            }

            Span<int> allIds = count <= 256 ? stackalloc int[count] : new int[count];
            for (int i = 0; i < count; i++)
            {
                allIds[i] = _simulator.GetAgentIdAtDenseIndex(i);
            }

            return OrderMove(allIds, worldPosition);
        }

        /// <summary>
        /// Convenience method commanding all non-kinematic agents to surround <paramref name="targetAgentId"/>.
        /// </summary>
        /// <param name="targetAgentId">Target agent identifier.</param>
        /// <returns>True if surround navigation started.</returns>
        public bool SetSurroundTarget(int targetAgentId)
        {
            EnsureInitialized();
            int count = _simulator.ActiveCount;
            if (count == 0)
            {
                return false;
            }

            Span<int> allIds = count <= 256 ? stackalloc int[count] : new int[count];
            for (int i = 0; i < count; i++)
            {
                allIds[i] = _simulator.GetAgentIdAtDenseIndex(i);
            }

            return OrderSurround(allIds, targetAgentId);
        }

        /// <summary>
        /// Places or removes a rectangular dynamic structure footprint on the navigation grid.
        /// </summary>
        /// <param name="minX">Minimum grid X index.</param>
        /// <param name="minY">Minimum grid Y index.</param>
        /// <param name="sizeX">Footprint width in cells.</param>
        /// <param name="sizeY">Footprint height in cells.</param>
        /// <param name="occupy">True to occupy; false to clear.</param>
        public void SetStructureFootprint(int minX, int minY, int sizeX, int sizeY, bool occupy)
        {
            EnsureInitialized();
            _grid.SetStructureFootprint(minX, minY, sizeX, sizeY, occupy);
        }

        /// <summary>
        /// Queries all active agents within <paramref name="radius"/> of a world-space point (XZ plane) without allocations.
        /// </summary>
        /// <param name="worldCenter">World-space query center.</param>
        /// <param name="radius">Query radius.</param>
        /// <param name="results">Caller-owned buffer receiving agent IDs.</param>
        /// <param name="excludeAgentId">Optional agent ID to exclude (-1 for none).</param>
        /// <returns>Number of matching agent IDs written into <paramref name="results"/>.</returns>
        public int QueryAgentsInRadius(Vector3 worldCenter, float radius, Span<int> results, int excludeAgentId = -1)
        {
            if (!_initialized)
            {
                return 0;
            }

            return _simulator.QueryAgentsInRadius(new Vector2(worldCenter.x, worldCenter.z), radius, results, excludeAgentId);
        }

        /// <summary>
        /// Finds the closest active agent to a world-space point (XZ plane).
        /// </summary>
        /// <param name="worldCenter">World-space query center.</param>
        /// <param name="maxRadius">Maximum search radius.</param>
        /// <param name="closestAgentId">Found agent ID, or -1 if none.</param>
        /// <param name="edgeDistance">Gap to the agent's collision edge.</param>
        /// <param name="excludeAgentId">Optional agent ID to exclude (-1 for none).</param>
        /// <returns>True if an agent was found; otherwise false.</returns>
        public bool TryGetClosestAgent(
            Vector3 worldCenter,
            float maxRadius,
            out int closestAgentId,
            out float edgeDistance,
            int excludeAgentId = -1)
        {
            closestAgentId = -1;
            edgeDistance = 0f;

            if (!_initialized)
            {
                return false;
            }

            return _simulator.TryGetClosestAgent(
                new Vector2(worldCenter.x, worldCenter.z),
                maxRadius,
                out closestAgentId,
                out edgeDistance,
                excludeAgentId);
        }

        /// <summary>
        /// Checks whether <paramref name="agentId"/> is contacting any blocked terrain, building, or map boundary cell.
        /// </summary>
        /// <param name="agentId">Agent identifier.</param>
        /// <param name="hitCell">Nearest contacting blocked cell coordinate.</param>
        /// <param name="tolerance">Extra contact margin beyond the agent's radius.</param>
        /// <returns>True if touching a blocked cell; otherwise false.</returns>
        public bool IsAgentTouchingObstacle(int agentId, out GridCoord hitCell, float tolerance = 0.05f)
        {
            if (!_initialized)
            {
                hitCell = default;
                return false;
            }

            return _simulator.IsAgentTouchingBlockedCell(_grid, agentId, tolerance, out hitCell);
        }

        /// <summary>
        /// Checks whether <paramref name="agentId"/> is within <paramref name="maxEdgeDistance"/> of <paramref name="building"/>'s outer wall.
        /// </summary>
        /// <param name="agentId">Agent identifier.</param>
        /// <param name="building">Target building component.</param>
        /// <param name="maxEdgeDistance">Allowed gap from agent edge to building wall (e.g. 0.35m melee, 5m ranged).</param>
        /// <returns>True if within range; otherwise false.</returns>
        public bool IsAgentInBuildingRange(int agentId, RtsBuildingComponent building, float maxEdgeDistance)
        {
            if (!_initialized || building == null)
            {
                return false;
            }

            GridCoord minCell = building.ComputeMinCell(_grid);
            return IsAgentInFootprintRange(agentId, minCell, building.SizeX, building.SizeY, maxEdgeDistance);
        }

        /// <summary>
        /// Checks whether <paramref name="agentId"/> is within <paramref name="maxEdgeDistance"/> of a rectangular grid footprint.
        /// </summary>
        /// <param name="agentId">Agent identifier.</param>
        /// <param name="minCell">Bottom-left footprint coordinate.</param>
        /// <param name="sizeX">Footprint width in cells.</param>
        /// <param name="sizeY">Footprint height in cells.</param>
        /// <param name="maxEdgeDistance">Allowed gap from agent edge to footprint edge.</param>
        /// <returns>True if within range; otherwise false.</returns>
        public bool IsAgentInFootprintRange(int agentId, GridCoord minCell, int sizeX, int sizeY, float maxEdgeDistance)
        {
            if (!_initialized || sizeX <= 0 || sizeY <= 0)
            {
                return false;
            }

            GetFootprintAabb(minCell, sizeX, sizeY, out Vector2 aabbMin, out Vector2 aabbMax);
            return _simulator.IsAgentInAabbRange(agentId, aabbMin, aabbMax, maxEdgeDistance);
        }

        /// <summary>
        /// Returns the edge-to-wall distance from <paramref name="agentId"/> to <paramref name="building"/>.
        /// </summary>
        /// <param name="agentId">Agent identifier.</param>
        /// <param name="building">Target building component.</param>
        /// <returns>Distance in world units (0 or negative if touching).</returns>
        public float GetDistanceToBuildingEdge(int agentId, RtsBuildingComponent building)
        {
            if (!_initialized || building == null)
            {
                return float.MaxValue;
            }

            GridCoord minCell = building.ComputeMinCell(_grid);
            GetFootprintAabb(minCell, building.SizeX, building.SizeY, out Vector2 aabbMin, out Vector2 aabbMax);
            return _simulator.GetDistanceToAabbEdge(agentId, aabbMin, aabbMax);
        }

        /// <summary>
        /// Queries all agents within <paramref name="range"/> of <paramref name="building"/>'s outer walls (e.g. tower aggro or aura).
        /// </summary>
        /// <param name="building">Target building component.</param>
        /// <param name="range">Range outside the building walls.</param>
        /// <param name="results">Caller-owned span populated with matching agent IDs.</param>
        /// <returns>Number of agent IDs written into <paramref name="results"/>.</returns>
        public int QueryAgentsNearBuilding(RtsBuildingComponent building, float range, Span<int> results)
        {
            if (!_initialized || building == null)
            {
                return 0;
            }

            GridCoord minCell = building.ComputeMinCell(_grid);
            return QueryAgentsNearFootprint(minCell, building.SizeX, building.SizeY, range, results);
        }

        /// <summary>
        /// Queries all agents within <paramref name="range"/> of a rectangular grid footprint.
        /// </summary>
        /// <param name="minCell">Bottom-left footprint coordinate.</param>
        /// <param name="sizeX">Footprint width in cells.</param>
        /// <param name="sizeY">Footprint height in cells.</param>
        /// <param name="range">Range outside the footprint edges.</param>
        /// <param name="results">Caller-owned span populated with matching agent IDs.</param>
        /// <returns>Number of agent IDs written into <paramref name="results"/>.</returns>
        public int QueryAgentsNearFootprint(GridCoord minCell, int sizeX, int sizeY, float range, Span<int> results)
        {
            if (!_initialized || sizeX <= 0 || sizeY <= 0)
            {
                return 0;
            }

            GetFootprintAabb(minCell, sizeX, sizeY, out Vector2 aabbMin, out Vector2 aabbMax);
            return _simulator.QueryAgentsInAabbRange(aabbMin, aabbMax, range, results);
        }

        private void GetFootprintAabb(GridCoord minCell, int sizeX, int sizeY, out Vector2 aabbMin, out Vector2 aabbMax)
        {
            float cellSize = _grid.CellSize;
            aabbMin = new Vector2(_grid.Origin.x + minCell.X * cellSize, _grid.Origin.z + minCell.Y * cellSize);
            aabbMax = aabbMin + new Vector2(sizeX * cellSize, sizeY * cellSize);
        }

        internal void RegisterAgentComponent(RtsAgentComponent component)
        {
            if (component.BoundListIndex >= 0)
            {
                return;
            }

            component.BoundListIndex = _agentComponents.Count;
            _agentComponents.Add(component);
        }

        internal void UnregisterAgentComponent(RtsAgentComponent component)
        {
            int index = component.BoundListIndex;
            if (index < 0 || index >= _agentComponents.Count)
            {
                return;
            }

            int lastIndex = _agentComponents.Count - 1;
            if (index != lastIndex)
            {
                RtsAgentComponent last = _agentComponents[lastIndex];
                _agentComponents[index] = last;
                last.BoundListIndex = index;
            }

            _agentComponents.RemoveAt(lastIndex);
            component.BoundListIndex = -1;
        }

        internal void RegisterDynamicFootprint(IRtsDynamicFootprint component)
        {
            if (component.BoundListIndex >= 0)
            {
                return;
            }

            component.BoundListIndex = _dynamicFootprints.Count;
            _dynamicFootprints.Add(component);
        }

        internal void UnregisterDynamicFootprint(IRtsDynamicFootprint component)
        {
            int index = component.BoundListIndex;
            if (index < 0 || index >= _dynamicFootprints.Count)
            {
                return;
            }

            int lastIndex = _dynamicFootprints.Count - 1;
            if (index != lastIndex)
            {
                IRtsDynamicFootprint last = _dynamicFootprints[lastIndex];
                _dynamicFootprints[index] = last;
                last.BoundListIndex = index;
            }

            _dynamicFootprints.RemoveAt(lastIndex);
            component.BoundListIndex = -1;
        }

        private void UpdateAgentOrders(float deltaTime)
        {
            int count = _simulator.ActiveCount;
            int gridVersion = _grid.Version;

            for (int i = 0; i < count; i++)
            {
                int agentId = _simulator.GetAgentIdAtDenseIndex(i);
                ref AgentOrder order = ref _orders[agentId];
                if (order.Type == AgentOrderType.None)
                {
                    continue;
                }

                CrowdAgent agent = _simulator.GetAgentAtDenseIndex(i);

                if (order.Type == AgentOrderType.SurroundAgent)
                {
                    UpdateSurroundOrder(agentId, agent, ref order, gridVersion, deltaTime);
                }
                else if (order.Type == AgentOrderType.ApproachFootprint)
                {
                    UpdateApproachFootprintOrder(agentId, agent, ref order, gridVersion, deltaTime);
                }
                else
                {
                    UpdateMoveOrder(agentId, agent, ref order, gridVersion, deltaTime);
                }
            }
        }

        private void UpdateMoveOrder(
            int agentId,
            CrowdAgent agent,
            ref AgentOrder order,
            int gridVersion,
            float deltaTime)
        {
            if (agent.IsSettled)
            {
                return;
            }

            if (order.FlowField == null || order.FlowField.GridVersion != gridVersion)
            {
                if (!RefreshOrderFlowField(ref order, order.TargetAnchor))
                {
                    _simulator.SetSettled(agentId, true);
                    return;
                }
            }

            Vector2 toSlot = order.TargetWorldPlanar - agent.Position;
            float distSq = toSlot.sqrMagnitude;
            float stopRadius = order.StopRadius > 0f ? order.StopRadius : _slotStopRadius;

            if (distSq <= stopRadius * stopRadius)
            {
                _simulator.SetSettled(agentId, true);
                _settledBlockTimers[agentId] = 0f;
                return;
            }

            if (_simulator.IsBlockedBySettledNeighbor(agentId))
            {
                // Brake immediately on contact with a settled squadmate so units park cleanly instead of orbiting allies.
                _simulator.SetDesiredDirection(agentId, Vector2.zero);
                _settledBlockTimers[agentId] += deltaTime;
                if (_settledBlockTimers[agentId] >= _settleWaitSeconds)
                {
                    _simulator.SetSettled(agentId, true);
                    _settledBlockTimers[agentId] = 0f;
                }

                return;
            }
            else if (_settledBlockTimers[agentId] > 0f)
            {
                _settledBlockTimers[agentId] = Mathf.Max(0f, _settledBlockTimers[agentId] - deltaTime * 2f);
            }

            if (TryGetDirectLineOfSightDirection(agent, order.FootprintSize, order.TargetAnchor, toSlot, distSq, out Vector2 directDir))
            {
                // Ease speed smoothly into the final formation slot to prevent overshooting.
                float dist = Mathf.Sqrt(distSq);
                float slowRadius = stopRadius * 3.5f;
                if (dist < slowRadius)
                {
                    directDir *= Mathf.Clamp(dist / slowRadius, 0.25f, 1f);
                }

                _simulator.SetDesiredDirection(agentId, directDir);
                return;
            }

            Vector2 flowDir = order.FlowField.SampleDirectionSmoothWorld(_grid, new Vector3(agent.Position.x, 0f, agent.Position.y));
            if (flowDir.sqrMagnitude < 0.01f && distSq > 1e-5f)
            {
                flowDir = toSlot / Mathf.Sqrt(distSq);
            }

            _simulator.SetDesiredDirection(agentId, flowDir);
        }

        private void UpdateSurroundOrder(
            int agentId,
            CrowdAgent agent,
            ref AgentOrder order,
            int gridVersion,
            float deltaTime)
        {
            if (!_simulator.IsValidAgent(order.TargetAgentId))
            {
                order.Type = AgentOrderType.None;
                _simulator.SetSettled(agentId, true);
                return;
            }

            CrowdAgent targetAgent = _simulator.GetAgent(order.TargetAgentId);
            order.TargetWorldPlanar = targetAgent.Position;

            Vector2 toTarget = targetAgent.Position - agent.Position;
            float distSq = toTarget.sqrMagnitude;
            float meleeDist = targetAgent.Radius + agent.Radius + _surroundMeleeMargin;

            if (agent.IsSettled)
            {
                float wakeDist = meleeDist + 0.45f;
                if (targetAgent.Velocity.sqrMagnitude > 0.04f && distSq > wakeDist * wakeDist)
                {
                    _simulator.SetSettled(agentId, false);
                    _settledBlockTimers[agentId] = 0f;
                    _orbitSignById[agentId] = 0;
                }
                else
                {
                    return;
                }
            }

            if (distSq <= meleeDist * meleeDist)
            {
                _simulator.SetDesiredFacing(agentId, distSq > 1e-5f ? toTarget / Mathf.Sqrt(distSq) : Vector2.zero);
                _simulator.SetSettled(agentId, true);
                _settledBlockTimers[agentId] = 0f;
                return;
            }

            GridCoord targetAnchor = WorldToAnchor(new Vector3(targetAgent.Position.x, 0f, targetAgent.Position.y), order.FootprintSize);
            if (order.FlowField == null || order.FlowField.GridVersion != gridVersion || targetAnchor != order.TargetAnchor)
            {
                if (!RefreshOrderFlowField(ref order, targetAnchor))
                {
                    _simulator.SetSettled(agentId, true);
                    return;
                }
            }

            if (distSq <= _surroundOrbitRadius * _surroundOrbitRadius && _simulator.IsBlockedBySettledNeighbor(agentId))
            {
                Vector2 radialIn = distSq > 1e-5f ? toTarget / Mathf.Sqrt(distSq) : Vector2.right;
                Vector2 ccwTangent = new Vector2(-radialIn.y, radialIn.x);

                if (_orbitSignById[agentId] == 0)
                {
                    float side = Vector2.Dot(agent.Velocity, ccwTangent);
                    _orbitSignById[agentId] = Mathf.Abs(side) > 0.05f
                        ? (side >= 0f ? (sbyte)1 : (sbyte)-1)
                        : ((agentId & 1) == 0 ? (sbyte)1 : (sbyte)-1);
                }

                _settledBlockTimers[agentId] += deltaTime;
                if (_settledBlockTimers[agentId] >= _surroundOrbitTimeout)
                {
                    _simulator.SetDesiredFacing(agentId, radialIn);
                    _simulator.SetSettled(agentId, true);
                    _settledBlockTimers[agentId] = 0f;
                    return;
                }

                Vector2 orbitDir = (ccwTangent * _orbitSignById[agentId] * 0.85f + radialIn * 0.15f).normalized;
                _simulator.SetDesiredDirection(agentId, orbitDir);
                return;
            }

            if (TryGetDirectLineOfSightDirection(agent, order.FootprintSize, order.TargetAnchor, toTarget, distSq, out Vector2 directDir))
            {
                _simulator.SetDesiredDirection(agentId, directDir);
                return;
            }

            Vector2 flowDir = order.FlowField.SampleDirectionSmoothWorld(_grid, new Vector3(agent.Position.x, 0f, agent.Position.y));
            if (flowDir.sqrMagnitude < 0.01f && distSq > 1e-5f)
            {
                flowDir = toTarget / Mathf.Sqrt(distSq);
            }

            _simulator.SetDesiredDirection(agentId, flowDir);
        }

        private void UpdateApproachFootprintOrder(
            int agentId,
            CrowdAgent agent,
            ref AgentOrder order,
            int gridVersion,
            float deltaTime)
        {
            if (agent.IsSettled)
            {
                return;
            }

            if (order.FlowField == null || order.FlowField.GridVersion != gridVersion)
            {
                if (!_flowFieldCache.TryGetOrBuildForFootprint(
                        _grid, _clearanceMap, order.TargetAnchor, order.TargetSizeX, order.TargetSizeY, order.FootprintSize, out FlowField rebuilt))
                {
                    _simulator.SetSettled(agentId, true);
                    return;
                }

                order.FlowField = rebuilt;
            }

            float closestX = Mathf.Clamp(agent.Position.x, order.TargetAabbMin.x, order.TargetAabbMax.x);
            float closestY = Mathf.Clamp(agent.Position.y, order.TargetAabbMin.y, order.TargetAabbMax.y);
            Vector2 toWall = new Vector2(closestX - agent.Position.x, closestY - agent.Position.y);
            float distSq = toWall.sqrMagnitude;

            float effectiveRange = Mathf.Max(order.AttackRange, _avoidanceSettings.WallAvoidanceMargin + 0.08f);
            float stopDist = agent.Radius + effectiveRange;

            if (distSq <= stopDist * stopDist)
            {
                _simulator.SetDesiredFacing(agentId, distSq > 1e-5f ? toWall / Mathf.Sqrt(distSq) : Vector2.zero);
                _simulator.SetSettled(agentId, true);
                _settledBlockTimers[agentId] = 0f;
                return;
            }

            bool isMelee = order.AttackRange <= 1f;
            if (_simulator.IsBlockedBySettledNeighbor(agentId))
            {
                if (isMelee && distSq <= _surroundOrbitRadius * _surroundOrbitRadius)
                {
                    Vector2 radialIn = distSq > 1e-5f ? toWall / Mathf.Sqrt(distSq) : Vector2.right;
                    Vector2 ccwTangent = new Vector2(-radialIn.y, radialIn.x);

                    if (_orbitSignById[agentId] == 0)
                    {
                        float side = Vector2.Dot(agent.Velocity, ccwTangent);
                        _orbitSignById[agentId] = Mathf.Abs(side) > 0.05f
                            ? (side >= 0f ? (sbyte)1 : (sbyte)-1)
                            : ((agentId & 1) == 0 ? (sbyte)1 : (sbyte)-1);
                    }

                    _settledBlockTimers[agentId] += deltaTime;
                    if (_settledBlockTimers[agentId] >= _surroundOrbitTimeout)
                    {
                        _simulator.SetDesiredFacing(agentId, radialIn);
                        _simulator.SetSettled(agentId, true);
                        _settledBlockTimers[agentId] = 0f;
                        return;
                    }

                    Vector2 orbitDir = (ccwTangent * _orbitSignById[agentId] * 0.85f + radialIn * 0.15f).normalized;
                    _simulator.SetDesiredDirection(agentId, orbitDir);
                    return;
                }

                float forwardSpeed = Vector2.Dot(agent.Velocity, agent.DesiredDirection);
                if (forwardSpeed < agent.MaxSpeed * 0.4f)
                {
                    _settledBlockTimers[agentId] += deltaTime;
                    if (_settledBlockTimers[agentId] >= _settleWaitSeconds)
                    {
                        _simulator.SetDesiredFacing(agentId, distSq > 1e-5f ? toWall / Mathf.Sqrt(distSq) : Vector2.zero);
                        _simulator.SetSettled(agentId, true);
                        _settledBlockTimers[agentId] = 0f;
                        return;
                    }
                }
                else
                {
                    _settledBlockTimers[agentId] = 0f;
                }
            }
            else if (_settledBlockTimers[agentId] > 0f)
            {
                _settledBlockTimers[agentId] = Mathf.Max(0f, _settledBlockTimers[agentId] - deltaTime * 2f);
            }

            if (distSq > 1e-5f)
            {
                Vector2 dirToWall = toWall / Mathf.Sqrt(distSq);
                GridCoord perimeterAnchor = ComputeClampedPerimeterAnchor(agent.Position, closestX, closestY, dirToWall, ref order);

                if (TryGetDirectLineOfSightDirection(agent, order.FootprintSize, perimeterAnchor, toWall, distSq, out Vector2 directDir))
                {
                    _simulator.SetDesiredDirection(agentId, directDir);
                    return;
                }
            }

            Vector2 flowDir = order.FlowField.SampleDirectionSmoothWorld(_grid, new Vector3(agent.Position.x, 0f, agent.Position.y));
            if (flowDir.sqrMagnitude < 0.01f && distSq > 1e-5f)
            {
                flowDir = toWall / Mathf.Sqrt(distSq);
            }

            _simulator.SetDesiredDirection(agentId, flowDir);
        }

        private GridCoord ComputeClampedPerimeterAnchor(
            Vector2 agentPos,
            float closestX,
            float closestY,
            Vector2 dirToWall,
            ref AgentOrder order)
        {
            float standoff = order.FootprintSize * 0.5f * _grid.CellSize + 0.05f;
            Vector3 standoffWorld = new Vector3(closestX - dirToWall.x * standoff, 0f, closestY - dirToWall.y * standoff);
            GridCoord anchor = WorldToAnchor(standoffWorld, order.FootprintSize);

            int ax = anchor.X;
            int ay = anchor.Y;

            if (agentPos.x < order.TargetAabbMin.x)
            {
                ax = Mathf.Min(ax, order.TargetAnchor.X - order.FootprintSize);
            }
            else if (agentPos.x > order.TargetAabbMax.x)
            {
                ax = Mathf.Max(ax, order.TargetAnchor.X + order.TargetSizeX);
            }

            if (agentPos.y < order.TargetAabbMin.y)
            {
                ay = Mathf.Min(ay, order.TargetAnchor.Y - order.FootprintSize);
            }
            else if (agentPos.y > order.TargetAabbMax.y)
            {
                ay = Mathf.Max(ay, order.TargetAnchor.Y + order.TargetSizeY);
            }

            return new GridCoord(ax, ay);
        }

        private bool TryGetDirectLineOfSightDirection(
            CrowdAgent agent,
            int footprintSize,
            GridCoord targetAnchor,
            Vector2 toTarget,
            float distSq,
            out Vector2 direction)
        {
            if (distSq <= 1e-5f)
            {
                direction = Vector2.zero;
                return false;
            }

            GridCoord unitAnchor = WorldToAnchor(new Vector3(agent.Position.x, 0f, agent.Position.y), footprintSize);
            if (PathSmoother.HasLineOfSight(_grid, _clearanceMap, unitAnchor, targetAnchor, footprintSize, respectTraversalCosts: true))
            {
                direction = toTarget / Mathf.Sqrt(distSq);
                return true;
            }

            direction = Vector2.zero;
            return false;
        }

        private bool RefreshOrderFlowField(ref AgentOrder order, GridCoord requestedAnchor)
        {
            if (!TryFindNearestTraversable(requestedAnchor, order.FootprintSize, 8, out GridCoord resolvedAnchor))
            {
                return false;
            }

            if (!_flowFieldCache.TryGetOrBuild(_grid, _clearanceMap, resolvedAnchor, order.FootprintSize, out FlowField field))
            {
                return false;
            }

            order.TargetAnchor = resolvedAnchor;
            order.FlowField = field;

            if (order.Type == AgentOrderType.MoveToPoint)
            {
                Vector3 resolvedWorld = AnchorToWorldCenter(resolvedAnchor, order.FootprintSize);
                order.TargetWorldPlanar = new Vector2(resolvedWorld.x, resolvedWorld.z);
            }

            _lastDebugFlowField = field;
            _lastDebugTarget = resolvedAnchor;
            _lastDebugFootprintSize = order.FootprintSize;
            _hasDebugTarget = true;
            return true;
        }

        private GridCoord WorldToAnchor(Vector3 worldPos, int footprintSize)
        {
            return footprintSize <= 1
                ? _grid.WorldToGrid(worldPos)
                : ClearanceMap.WorldToAnchor(_grid, worldPos, footprintSize);
        }

        private Vector3 AnchorToWorldCenter(GridCoord anchor, int footprintSize)
        {
            return footprintSize <= 1
                ? _grid.GridToWorld(anchor)
                : ClearanceMap.AnchorToWorldCenter(_grid, anchor, footprintSize);
        }

        private bool TryFindNearestTraversable(GridCoord center, int footprintSize, int maxRadius, out GridCoord result)
        {
            int clampedX = Mathf.Clamp(center.X, 0, _grid.Width - 1);
            int clampedY = Mathf.Clamp(center.Y, 0, _grid.Height - 1);
            if (_clearanceMap.IsTraversable(clampedX, clampedY, footprintSize))
            {
                result = new GridCoord(clampedX, clampedY);
                return true;
            }

            int bestDistSq = int.MaxValue;
            GridCoord bestCoord = default;
            bool found = false;

            for (int r = 1; r <= maxRadius; r++)
            {
                int minX = Mathf.Max(0, clampedX - r);
                int maxX = Mathf.Min(_grid.Width - 1, clampedX + r);
                int minY = Mathf.Max(0, clampedY - r);
                int maxY = Mathf.Min(_grid.Height - 1, clampedY + r);

                for (int y = minY; y <= maxY; y++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        if (!_clearanceMap.IsTraversable(x, y, footprintSize))
                        {
                            continue;
                        }

                        int dx = x - clampedX;
                        int dy = y - clampedY;
                        int distSq = dx * dx + dy * dy;
                        if (distSq < bestDistSq)
                        {
                            bestDistSq = distSq;
                            bestCoord = new GridCoord(x, y);
                            found = true;
                        }
                    }
                }

                if (found)
                {
                    result = bestCoord;
                    return true;
                }
            }

            result = default;
            return false;
        }

        private int NextOrderGroupId()
        {
            if (_nextOrderGroupId == int.MaxValue)
            {
                _nextOrderGroupId = 1;
            }

            return _nextOrderGroupId++;
        }

        private void EnsureAgentOrderCapacity(int agentId)
        {
            if (agentId < _orders.Length)
            {
                return;
            }

            int newLength = Math.Max(agentId + 1, _orders.Length * 2);
            Array.Resize(ref _orders, newLength);
            Array.Resize(ref _settledBlockTimers, newLength);
            Array.Resize(ref _orbitSignById, newLength);
        }

        private void EnsureFormationScratchCapacity(int count)
        {
            if (count <= _formationScratchIds.Length)
            {
                return;
            }

            int newLength = Math.Max(count, _formationScratchIds.Length * 2);
            Array.Resize(ref _formationScratchIds, newLength);
            Array.Resize(ref _formationFrontScores, newLength);
            Array.Resize(ref _formationRightScores, newLength);
        }
    }
}