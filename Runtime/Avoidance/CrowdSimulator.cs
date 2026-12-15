using System;
using Siphome.RtsPathfinding.Grid;
using UnityEngine;

namespace Siphome.RtsPathfinding.Avoidance
{
    /// <summary>
    /// Simulates local crowd avoidance, turn-rate limited steering, tangential deadlock breaking,
    /// and obstacle depenetration with multi-threaded hot passes and zero GC allocations.
    /// </summary>
    public sealed class CrowdSimulator
    {
        private const int ParallelThreshold = 192;

        private readonly CrowdAvoidanceSettings _settings;
        private readonly SpatialHashGrid _spatialHash;
        private readonly ParallelBatchRunner _parallelRunner;
        private readonly Action<int, int> _steerRangeCallback;
        private readonly Action<int, int> _clampRangeCallback;

        private CrowdAgent[] _agents;
        private Vector2[] _nextVelocities;
        private bool[] _blockedBySettled;
        private int[] _idToDense;
        private int[] _denseToId;
        private int[] _freeIds;

        private int _activeCount;
        private int _nextId;
        private int _freeTop;
        private float _maxAgentRadius;

        // Per-step read-only context shared across worker threads during a single Step() call.
        private IGridMap _stepGrid;
        private CellFlags[] _stepFlags;
        private int _stepGridWidth;
        private int _stepGridHeight;
        private float _stepCellSize;
        private float _stepInvCellSize;
        private Vector3 _stepOrigin;
        private float _stepDeltaTime;

        /// <summary>
        /// Gets the number of currently active agents in the simulation.
        /// </summary>
        public int ActiveCount => _activeCount;

        /// <summary>
        /// Gets the active avoidance tuning settings.
        /// </summary>
        public CrowdAvoidanceSettings Settings => _settings;

        /// <summary>
        /// Initializes a new <see cref="CrowdSimulator"/>.
        /// </summary>
        /// <param name="settings">Tuning settings instance (or null to use defaults).</param>
        /// <param name="spatialHashCellSize">Cell size for the internal neighbor hash grid.</param>
        /// <param name="initialCapacity">Initial agent capacity.</param>
        public CrowdSimulator(
            CrowdAvoidanceSettings settings = null,
            float spatialHashCellSize = 2f,
            int initialCapacity = 128)
        {
            _settings = settings ?? new CrowdAvoidanceSettings();
            int capacity = Math.Max(16, initialCapacity);

            _spatialHash = new SpatialHashGrid(spatialHashCellSize, capacity);
            _parallelRunner = ParallelBatchRunner.Shared;
            _steerRangeCallback = ComputeSteeredVelocitiesRange;
            _clampRangeCallback = ClampAgentsRange;

            _agents = new CrowdAgent[capacity];
            _nextVelocities = new Vector2[capacity];
            _blockedBySettled = new bool[capacity];
            _idToDense = new int[capacity];
            _denseToId = new int[capacity];
            _freeIds = new int[capacity];

            Array.Fill(_idToDense, -1);
            _maxAgentRadius = 0.5f;
        }

        /// <summary>
        /// Adds a new agent to the simulation and returns its stable integer handle.
        /// </summary>
        /// <param name="position">Initial XZ world position.</param>
        /// <param name="radius">Collision radius.</param>
        /// <param name="maxSpeed">Maximum movement speed.</param>
        /// <param name="isKinematic">True if the agent cannot be pushed by neighbors.</param>
        /// <returns>Stable agent identifier used for subsequent queries and updates.</returns>
        public int AddAgent(Vector2 position, float radius, float maxSpeed, bool isKinematic = false)
        {
            float clampedRadius = Mathf.Max(0.05f, radius);
            float clampedSpeed = Mathf.Max(0f, maxSpeed);

            int id = _freeTop > 0 ? _freeIds[--_freeTop] : _nextId++;
            EnsureCapacity(Math.Max(_activeCount + 1, id + 1));

            int denseIndex = _activeCount++;
            _agents[denseIndex] = new CrowdAgent(position, clampedRadius, clampedSpeed, isKinematic);
            _blockedBySettled[denseIndex] = false;
            _idToDense[id] = denseIndex;
            _denseToId[denseIndex] = id;

            if (clampedRadius > _maxAgentRadius)
            {
                _maxAgentRadius = clampedRadius;
            }

            return id;
        }

        /// <summary>
        /// Removes an agent by its stable identifier in O(1) time via swap-remove.
        /// </summary>
        /// <param name="agentId">Identifier returned by <see cref="AddAgent"/>.</param>
        /// <returns>True if the agent existed and was removed; otherwise false.</returns>
        public bool RemoveAgent(int agentId)
        {
            if (!IsValidAgent(agentId))
            {
                return false;
            }

            int denseIndex = _idToDense[agentId];
            int lastDense = _activeCount - 1;

            if (denseIndex != lastDense)
            {
                int movedId = _denseToId[lastDense];
                _agents[denseIndex] = _agents[lastDense];
                _blockedBySettled[denseIndex] = _blockedBySettled[lastDense];
                _denseToId[denseIndex] = movedId;
                _idToDense[movedId] = denseIndex;
            }

            _idToDense[agentId] = -1;
            _freeIds[_freeTop++] = agentId;
            _activeCount--;
            return true;
        }

        /// <summary>
        /// Checks whether <paramref name="agentId"/> currently refers to an active agent.
        /// </summary>
        /// <param name="agentId">Agent identifier.</param>
        /// <returns>True if valid and active; otherwise false.</returns>
        public bool IsValidAgent(int agentId)
        {
            return (uint)agentId < (uint)_idToDense.Length && _idToDense[agentId] >= 0;
        }

        /// <summary>
        /// Gets a copy of the state of an active agent by its stable identifier.
        /// </summary>
        /// <param name="agentId">Agent identifier.</param>
        /// <returns>Current agent state.</returns>
        public CrowdAgent GetAgent(int agentId)
        {
            return _agents[_idToDense[agentId]];
        }

        /// <summary>
        /// Gets a copy of the agent state at a dense iteration index [0, ActiveCount).
        /// </summary>
        /// <param name="denseIndex">Dense index.</param>
        /// <returns>Current agent state.</returns>
        public CrowdAgent GetAgentAtDenseIndex(int denseIndex)
        {
            return _agents[denseIndex];
        }

        /// <summary>
        /// Gets the stable identifier of the agent stored at <paramref name="denseIndex"/>.
        /// </summary>
        /// <param name="denseIndex">Dense index in [0, ActiveCount).</param>
        /// <returns>Stable agent identifier.</returns>
        public int GetAgentIdAtDenseIndex(int denseIndex)
        {
            return _denseToId[denseIndex];
        }

        /// <summary>
        /// Returns whether the agent contacted a settled neighbor from the same order group blocking its desired direction.
        /// </summary>
        /// <param name="agentId">Agent identifier.</param>
        /// <returns>True if a settled same-group neighbor is directly blocking forward movement.</returns>
        public bool IsBlockedBySettledNeighbor(int agentId)
        {
            if (!IsValidAgent(agentId))
            {
                return false;
            }

            return _blockedBySettled[_idToDense[agentId]];
        }

        /// <summary>
        /// Assigns the active movement order group identifier for an agent so arrival propagation stays scoped to its squad.
        /// </summary>
        /// <param name="agentId">Agent identifier.</param>
        /// <param name="orderGroupId">Order group identifier.</param>
        public void SetOrderGroupId(int agentId, int orderGroupId)
        {
            if (!IsValidAgent(agentId))
            {
                return;
            }

            _agents[_idToDense[agentId]].OrderGroupId = orderGroupId;
        }

        /// <summary>
        /// Updates the settled state of an agent.
        /// </summary>
        /// <param name="agentId">Agent identifier.</param>
        /// <param name="settled">True if settled at destination; false if still navigating.</param>
        public void SetSettled(int agentId, bool settled)
        {
            if (!IsValidAgent(agentId))
            {
                return;
            }

            int denseIndex = _idToDense[agentId];
            _agents[denseIndex].IsSettled = settled;
            if (settled)
            {
                _agents[denseIndex].DesiredDirection = Vector2.zero;
            }
        }

        /// <summary>
        /// Updates the desired planar movement direction for an agent.
        /// </summary>
        /// <param name="agentId">Agent identifier.</param>
        /// <param name="direction">Normalized movement direction, or zero when stopped.</param>
        public void SetDesiredDirection(int agentId, Vector2 direction)
        {
            if (!IsValidAgent(agentId))
            {
                return;
            }

            float sqrMag = direction.sqrMagnitude;
            _agents[_idToDense[agentId]].DesiredDirection = sqrMag > 1f
                ? direction / Mathf.Sqrt(sqrMag)
                : direction;
        }

        /// <summary>
        /// Teleports an agent to a new planar position and resets its velocity.
        /// </summary>
        /// <param name="agentId">Agent identifier.</param>
        /// <param name="position">New XZ world position.</param>
        public void SetPosition(int agentId, Vector2 position)
        {
            if (!IsValidAgent(agentId))
            {
                return;
            }

            int denseIndex = _idToDense[agentId];
            _agents[denseIndex].Position = position;
            _agents[denseIndex].Velocity = Vector2.zero;
        }

        /// <summary>
        /// Advances the crowd simulation by <paramref name="deltaTime"/> seconds against <paramref name="grid"/>.
        /// </summary>
        /// <param name="grid">Navigation grid used for obstacle avoidance and position clamping.</param>
        /// <param name="deltaTime">Simulation time step in seconds.</param>
        public void Step(IGridMap grid, float deltaTime)
        {
            if (grid == null)
            {
                throw new ArgumentNullException(nameof(grid));
            }

            if (deltaTime <= 0f || _activeCount == 0)
            {
                return;
            }

            _stepGrid = grid;
            _stepFlags = grid is GridMap concreteGrid ? concreteGrid.FlagsBuffer : null;
            _stepGridWidth = grid.Width;
            _stepGridHeight = grid.Height;
            _stepCellSize = grid.CellSize;
            _stepInvCellSize = 1f / _stepCellSize;
            _stepOrigin = grid.Origin;
            _stepDeltaTime = deltaTime;

            RebuildSpatialHash();
            _parallelRunner.Run(_activeCount, ParallelThreshold, _steerRangeCallback);
            IntegratePositions(deltaTime);
            ResolveCollisions();

            _stepGrid = null;
            _stepFlags = null;
        }

        private void RebuildSpatialHash()
        {
            _spatialHash.EnsureAgentCapacity(_activeCount);
            _spatialHash.Clear();

            for (int i = 0; i < _activeCount; i++)
            {
                _spatialHash.Insert(i, _agents[i].Position);
            }
        }

        private void ComputeSteeredVelocitiesRange(int startIndex, int endIndex)
        {
            float dt = _stepDeltaTime;
            float maxAccelStep = _settings.Acceleration * dt;
            float maxTurnRad = _settings.MaxTurnDegreesPerSecond * Mathf.Deg2Rad * dt;
            float separationWeight = _settings.SeparationWeight;
            float tangentialBias = _settings.TangentialBias;
            float neighborPadding = _settings.NeighborPadding;
            float wallMargin = _settings.WallAvoidanceMargin;
            float wallWeight = _settings.WallAvoidanceWeight;

            for (int i = startIndex; i < endIndex; i++)
            {
                CrowdAgent agent = _agents[i];
                if (agent.IsKinematic)
                {
                    _blockedBySettled[i] = false;
                    _nextVelocities[i] = Vector2.MoveTowards(agent.Velocity, agent.DesiredDirection * agent.MaxSpeed, maxAccelStep);
                    continue;
                }

                Vector2 desiredVelocity = agent.DesiredDirection * agent.MaxSpeed;
                Vector2 avoidanceForce = ComputeNeighborAvoidance(
                    i,
                    agent,
                    separationWeight,
                    tangentialBias,
                    neighborPadding,
                    out bool blockedBySettled);

                _blockedBySettled[i] = blockedBySettled;

                if (wallWeight > 0f)
                {
                    avoidanceForce += ComputeWallRepulsion(agent.Position, agent.Radius, wallMargin) * wallWeight;
                }

                Vector2 targetVelocity = desiredVelocity + avoidanceForce * agent.MaxSpeed;
                float targetSpeedSq = targetVelocity.sqrMagnitude;
                float maxSpeedSq = agent.MaxSpeed * agent.MaxSpeed;
                if (targetSpeedSq > maxSpeedSq && targetSpeedSq > 1e-6f)
                {
                    targetVelocity *= agent.MaxSpeed / Mathf.Sqrt(targetSpeedSq);
                }

                _nextVelocities[i] = SteerVelocityWithTurnRate(agent.Velocity, targetVelocity, maxAccelStep, maxTurnRad);
            }
        }

        private static Vector2 SteerVelocityWithTurnRate(
            Vector2 currentVelocity,
            Vector2 targetVelocity,
            float maxAccelStep,
            float maxTurnRad)
        {
            if (maxTurnRad <= 0f)
            {
                return Vector2.MoveTowards(currentVelocity, targetVelocity, maxAccelStep);
            }

            float currentSpeedSq = currentVelocity.sqrMagnitude;
            float targetSpeedSq = targetVelocity.sqrMagnitude;
            if (currentSpeedSq < 0.04f || targetSpeedSq < 0.04f)
            {
                return Vector2.MoveTowards(currentVelocity, targetVelocity, maxAccelStep);
            }

            float currentSpeed = Mathf.Sqrt(currentSpeedSq);
            float targetSpeed = Mathf.Sqrt(targetSpeedSq);
            Vector2 currentDir = currentVelocity / currentSpeed;
            Vector2 targetDir = targetVelocity / targetSpeed;

            float dot = Mathf.Clamp(currentDir.x * targetDir.x + currentDir.y * targetDir.y, -1f, 1f);
            float angle = Mathf.Acos(dot);

            Vector2 nextDir;
            if (angle <= maxTurnRad)
            {
                nextDir = targetDir;
            }
            else
            {
                float cross = currentDir.x * targetDir.y - currentDir.y * targetDir.x;
                float signedDelta = cross >= 0f ? maxTurnRad : -maxTurnRad;
                float cos = Mathf.Cos(signedDelta);
                float sin = Mathf.Sin(signedDelta);
                nextDir = new Vector2(currentDir.x * cos - currentDir.y * sin, currentDir.x * sin + currentDir.y * cos);
            }

            // Slow down quadratically on sharp turns so units pivot tightly instead of orbiting targets.
            float turnSpeedScale = angle > 0.25f ? Mathf.Max(0.1f, dot * dot) : 1f;
            float nextSpeed = Mathf.MoveTowards(currentSpeed, targetSpeed * turnSpeedScale, maxAccelStep);
            return nextDir * nextSpeed;
        }

        private Vector2 ComputeNeighborAvoidance(
            int selfIndex,
            CrowdAgent agent,
            float separationWeight,
            float tangentialBias,
            float neighborPadding,
            out bool blockedBySettled)
        {
            Vector2 force = Vector2.zero;
            blockedBySettled = false;

            float queryRadius = agent.Radius + _maxAgentRadius + neighborPadding;
            _spatialHash.GetQueryBounds(agent.Position, queryRadius, out int minX, out int maxX, out int minY, out int maxY);

            bool agentMoving = agent.DesiredDirection.sqrMagnitude > 0.01f;

            for (int cy = minY; cy <= maxY; cy++)
            {
                for (int cx = minX; cx <= maxX; cx++)
                {
                    int other = _spatialHash.GetBucketHead(cx, cy);
                    while (other != -1)
                    {
                        if (other != selfIndex && _spatialHash.MatchesCell(other, cx, cy))
                        {
                            CrowdAgent neighbor = _agents[other];
                            Vector2 diff = agent.Position - neighbor.Position;
                            float combinedRadius = agent.Radius + neighbor.Radius;
                            float personalSpace = combinedRadius + neighborPadding;
                            float distSq = diff.sqrMagnitude;

                            if (distSq < personalSpace * personalSpace)
                            {
                                Vector2 normal;
                                float dist;
                                if (distSq < 1e-6f)
                                {
                                    normal = selfIndex < other ? new Vector2(0.97f, 0.24f) : new Vector2(-0.97f, -0.24f);
                                    dist = 0f;
                                }
                                else
                                {
                                    dist = Mathf.Sqrt(distSq);
                                    normal = diff / dist;
                                }

                                bool sameOrderGroup = neighbor.OrderGroupId == agent.OrderGroupId;

                                if (agentMoving && neighbor.IsSettled && !neighbor.IsKinematic && sameOrderGroup &&
                                    dist <= personalSpace + 0.04f)
                                {
                                    float forwardBlock = -(agent.DesiredDirection.x * normal.x + agent.DesiredDirection.y * normal.y);
                                    if (forwardBlock > 0.1f)
                                    {
                                        blockedBySettled = true;
                                    }
                                }

                                float strength = (personalSpace - dist) / personalSpace;
                                force += normal * (strength * separationWeight);

                                if (agentMoving && tangentialBias > 0f && (!neighbor.IsSettled || !sameOrderGroup))
                                {
                                    Vector2 relVel = agent.Velocity - neighbor.Velocity;
                                    float approachSpeed = -(relVel.x * normal.x + relVel.y * normal.y);
                                    if (approachSpeed > 0.05f)
                                    {
                                        force += new Vector2(normal.y, -normal.x) * (strength * tangentialBias);
                                    }
                                }
                            }
                        }

                        other = _spatialHash.GetNext(other);
                    }
                }
            }

            return force;
        }

        private Vector2 ComputeWallRepulsion(Vector2 position, float radius, float margin)
        {
            Vector2 repulsion = Vector2.zero;
            float checkRadius = radius + margin;
            float cellSize = _stepCellSize;
            float invCell = _stepInvCellSize;
            Vector3 origin = _stepOrigin;
            int width = _stepGridWidth;
            int height = _stepGridHeight;
            CellFlags[] flags = _stepFlags;

            int centerX = Mathf.FloorToInt((position.x - origin.x) * invCell);
            int centerY = Mathf.FloorToInt((position.y - origin.z) * invCell);
            int cellSpan = Mathf.Max(1, Mathf.CeilToInt(checkRadius * invCell));
            float checkRadiusSq = checkRadius * checkRadius;

            int minX = centerX - cellSpan;
            int maxX = centerX + cellSpan;
            int minY = centerY - cellSpan;
            int maxY = centerY + cellSpan;

            for (int y = minY; y <= maxY; y++)
            {
                int rowOffset = y * width;
                for (int x = minX; x <= maxX; x++)
                {
                    bool walkable = (uint)x < (uint)width && (uint)y < (uint)height &&
                                    (flags != null
                                        ? (flags[rowOffset + x] & CellFlags.ImpassableMask) == CellFlags.None
                                        : _stepGrid.IsWalkable(x, y));

                    if (walkable)
                    {
                        continue;
                    }

                    float cellMinX = origin.x + x * cellSize;
                    float cellMaxX = cellMinX + cellSize;
                    float cellMinZ = origin.z + y * cellSize;
                    float cellMaxZ = cellMinZ + cellSize;

                    float closestX = Mathf.Clamp(position.x, cellMinX, cellMaxX);
                    float closestZ = Mathf.Clamp(position.y, cellMinZ, cellMaxZ);

                    float dx = position.x - closestX;
                    float dy = position.y - closestZ;
                    float distSq = dx * dx + dy * dy;

                    if (distSq < checkRadiusSq && distSq > 1e-6f)
                    {
                        float dist = Mathf.Sqrt(distSq);
                        float strength = (checkRadius - dist) / checkRadius;
                        repulsion += new Vector2(dx / dist, dy / dist) * strength;
                    }
                }
            }

            return repulsion;
        }

        private void IntegratePositions(float deltaTime)
        {
            for (int i = 0; i < _activeCount; i++)
            {
                _agents[i].Velocity = _nextVelocities[i];
                _agents[i].Position += _nextVelocities[i] * deltaTime;
            }
        }

        private void ResolveCollisions()
        {
            int iterations = _settings.SolverIterations;
            float stiffness = _settings.OverlapResolutionStiffness;

            if (stiffness > 0f)
            {
                RebuildSpatialHash();
            }

            for (int iter = 0; iter < iterations; iter++)
            {
                if (stiffness > 0f)
                {
                    ResolveAgentOverlaps(stiffness);
                }

                _parallelRunner.Run(_activeCount, ParallelThreshold, _clampRangeCallback);
            }
        }

        private void ResolveAgentOverlaps(float stiffness)
        {
            for (int i = 0; i < _activeCount; i++)
            {
                Vector2 posA = _agents[i].Position;
                float radiusA = _agents[i].Radius;
                bool kinA = _agents[i].IsKinematic;
                float queryRadius = radiusA + _maxAgentRadius;

                _spatialHash.GetQueryBounds(posA, queryRadius, out int minX, out int maxX, out int minY, out int maxY);

                for (int cy = minY; cy <= maxY; cy++)
                {
                    for (int cx = minX; cx <= maxX; cx++)
                    {
                        int other = _spatialHash.GetBucketHead(cx, cy);
                        while (other != -1)
                        {
                            if (other > i && _spatialHash.MatchesCell(other, cx, cy))
                            {
                                bool kinB = _agents[other].IsKinematic;
                                if (!(kinA && kinB))
                                {
                                    Vector2 posB = _agents[other].Position;
                                    Vector2 diff = posA - posB;
                                    float combinedRadius = radiusA + _agents[other].Radius;
                                    float distSq = diff.sqrMagnitude;

                                    if (distSq < combinedRadius * combinedRadius)
                                    {
                                        Vector2 normal;
                                        float overlap;

                                        if (distSq < 1e-6f)
                                        {
                                            normal = new Vector2(1f, 0f);
                                            overlap = combinedRadius;
                                        }
                                        else
                                        {
                                            float dist = Mathf.Sqrt(distSq);
                                            normal = diff / dist;
                                            overlap = combinedRadius - dist;
                                        }

                                        if (kinA)
                                        {
                                            _agents[other].Position = posB - normal * (overlap * stiffness);
                                        }
                                        else if (kinB)
                                        {
                                            posA += normal * (overlap * stiffness);
                                        }
                                        else
                                        {
                                            Vector2 correction = normal * (overlap * 0.5f * stiffness);
                                            posA += correction;
                                            _agents[other].Position = posB - correction;
                                        }
                                    }
                                }
                            }

                            other = _spatialHash.GetNext(other);
                        }
                    }
                }

                _agents[i].Position = posA;
            }
        }

        private void ClampAgentsRange(int startIndex, int endIndex)
        {
            Vector3 origin = _stepOrigin;
            float cellSize = _stepCellSize;
            float invCell = _stepInvCellSize;
            int width = _stepGridWidth;
            int height = _stepGridHeight;
            CellFlags[] flags = _stepFlags;

            float worldMinX = origin.x;
            float worldMaxX = origin.x + width * cellSize;
            float worldMinZ = origin.z;
            float worldMaxZ = origin.z + height * cellSize;

            for (int i = startIndex; i < endIndex; i++)
            {
                Vector2 pos = _agents[i].Position;
                float radius = _agents[i].Radius;
                float radiusSq = radius * radius;

                int centerX = Mathf.FloorToInt((pos.x - origin.x) * invCell);
                int centerY = Mathf.FloorToInt((pos.y - origin.z) * invCell);
                int cellSpan = Mathf.Max(1, Mathf.CeilToInt(radius * invCell));

                int minX = Mathf.Max(0, centerX - cellSpan);
                int maxX = Mathf.Min(width - 1, centerX + cellSpan);
                int minY = Mathf.Max(0, centerY - cellSpan);
                int maxY = Mathf.Min(height - 1, centerY + cellSpan);

                for (int y = minY; y <= maxY; y++)
                {
                    int rowOffset = y * width;
                    for (int x = minX; x <= maxX; x++)
                    {
                        bool walkable = flags != null
                            ? (flags[rowOffset + x] & CellFlags.ImpassableMask) == CellFlags.None
                            : _stepGrid.IsWalkable(x, y);

                        if (walkable)
                        {
                            continue;
                        }

                        float cellMinX = origin.x + x * cellSize;
                        float cellMaxX = cellMinX + cellSize;
                        float cellMinZ = origin.z + y * cellSize;
                        float cellMaxZ = cellMinZ + cellSize;

                        float closestX = Mathf.Clamp(pos.x, cellMinX, cellMaxX);
                        float closestZ = Mathf.Clamp(pos.y, cellMinZ, cellMaxZ);

                        float dx = pos.x - closestX;
                        float dy = pos.y - closestZ;
                        float distSq = dx * dx + dy * dy;

                        if (distSq >= radiusSq)
                        {
                            continue;
                        }

                        if (distSq > 1e-6f)
                        {
                            float dist = Mathf.Sqrt(distSq);
                            float push = (radius - dist) / dist;
                            pos.x += dx * push;
                            pos.y += dy * push;
                        }
                        else
                        {
                            float toLeft = pos.x - cellMinX;
                            float toRight = cellMaxX - pos.x;
                            float toBottom = pos.y - cellMinZ;
                            float toTop = cellMaxZ - pos.y;

                            float minPen = toLeft;
                            int axis = 0;
                            if (toRight < minPen) { minPen = toRight; axis = 1; }
                            if (toBottom < minPen) { minPen = toBottom; axis = 2; }
                            if (toTop < minPen) { axis = 3; }

                            switch (axis)
                            {
                                case 0: pos.x = cellMinX - radius; break;
                                case 1: pos.x = cellMaxX + radius; break;
                                case 2: pos.y = cellMinZ - radius; break;
                                default: pos.y = cellMaxZ + radius; break;
                            }
                        }
                    }
                }

                pos.x = Mathf.Clamp(pos.x, worldMinX + radius, worldMaxX - radius);
                pos.y = Mathf.Clamp(pos.y, worldMinZ + radius, worldMaxZ - radius);
                _agents[i].Position = pos;
            }
        }

        private void EnsureCapacity(int requiredCapacity)
        {
            if (requiredCapacity <= _agents.Length)
            {
                return;
            }

            int newCapacity = Math.Max(requiredCapacity, _agents.Length * 2);
            int oldIdLength = _idToDense.Length;

            Array.Resize(ref _agents, newCapacity);
            Array.Resize(ref _nextVelocities, newCapacity);
            Array.Resize(ref _blockedBySettled, newCapacity);
            Array.Resize(ref _idToDense, newCapacity);
            Array.Resize(ref _denseToId, newCapacity);
            Array.Resize(ref _freeIds, newCapacity);

            Array.Fill(_idToDense, -1, oldIdLength, newCapacity - oldIdLength);
        }

        /// <summary>
        /// Sets the target facing direction used to align settled agents into uniform formation orientation.
        /// </summary>
        /// <param name="agentId">Agent identifier.</param>
        /// <param name="facing">Normalized planar facing direction, or zero to keep current orientation.</param>
        public void SetDesiredFacing(int agentId, Vector2 facing)
        {
            if (!IsValidAgent(agentId))
            {
                return;
            }

            float sqrMag = facing.sqrMagnitude;
            _agents[_idToDense[agentId]].DesiredFacing = sqrMag > 1e-4f
                ? facing / Mathf.Sqrt(sqrMag)
                : Vector2.zero;
        }
    }
}