using System;
using System.Collections.Generic;
using Siphome.RtsPathfinding;
using Siphome.RtsPathfinding.Avoidance;
using Siphome.RtsPathfinding.Components;
using Siphome.RtsPathfinding.Grid;
using Siphome.RtsPathfinding.Pathfinding;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace RtsPathfindingSandbox
{
    /// <summary>
    /// Test controller attached to a unit with <see cref="RtsAgentComponent"/>
    /// that navigates via smoothed A* on ground click and approaches the nearest wall face
    /// when clicking an attackable <see cref="RtsBuildingComponent"/>.
    /// </summary>
    [RequireComponent(typeof(RtsAgentComponent))]
    public sealed class SingleUnitClickMoveTester : MonoBehaviour
    {
        [Header("Optional References (Auto-Resolved If Null)")]
        [SerializeField]
        private RtsCrowdWorld _crowdWorld;

        [SerializeField]
        private Terrain _sceneTerrain;

        [Header("Navigation & Building Attack")]
        [SerializeField, Min(0.1f)]
        private float _waypointReachRadius = 0.55f;

        [SerializeField, Min(0.1f)]
        private float _goalStopRadius = 0.45f;

        [SerializeField, Min(0.1f)]
        private float _buildingAttackRange = 0.35f;

        [SerializeField, Min(0.05f)]
        private float _settleWaitSeconds = 0.25f;

        private readonly List<GridCoord> _path = new List<GridCoord>(128);

        private RtsAgentComponent _agent;
        private Camera _mainCamera;
        private TerrainCollider _terrainCollider;
        private AStarPathfinder _pathfinder;

        private bool _hasPath;
        private int _waypointIndex;
        private int _pathGridVersion = -1;
        private float _blockedTimer;
        private Vector3 _goalWorldPosition;
        private RtsBuildingComponent _targetedBuilding;

        private void Awake()
        {
            _agent = GetComponent<RtsAgentComponent>();
            _mainCamera = Camera.main;

            if (_sceneTerrain == null)
            {
                _sceneTerrain = Terrain.activeTerrain;
            }

            if (_sceneTerrain != null)
            {
                _sceneTerrain.TryGetComponent(out _terrainCollider);
            }
        }

        private void Start()
        {
            if (_crowdWorld == null)
            {
                _crowdWorld = RtsCrowdWorld.Current;
            }

            if (_crowdWorld == null)
            {
                Debug.LogError($"{nameof(SingleUnitClickMoveTester)} could not find an active {nameof(RtsCrowdWorld)}.", this);
                enabled = false;
                return;
            }

            _crowdWorld.EnsureInitialized();
            _agent.BindWorld(_crowdWorld);
            _pathfinder = new AStarPathfinder(_crowdWorld.Grid.CellCount);
        }

        private void Update()
        {
            if (_mainCamera == null || _crowdWorld == null || _agent.AgentId < 0)
            {
                return;
            }

            if (!WasLeftMousePressed())
            {
                return;
            }

            Ray ray = _mainCamera.ScreenPointToRay(GetPointerPosition());

            if (TryRaycastBuilding(ray, out RtsBuildingComponent building))
            {
                OrderAttackBuilding(building);
                return;
            }

            if (TryRaycastTerrain(ray, out Vector3 targetPoint))
            {
                _targetedBuilding = null;
                // Clear any prior RtsCrowdWorld FlowField order before steering via local A*.
                _crowdWorld.OrderStop(_agent.AgentId);
                RequestPathTo(targetPoint);
            }
        }

        private void FixedUpdate()
        {
            if (!_hasPath || _crowdWorld == null || _agent.AgentId < 0)
            {
                return;
            }

            IGridMap grid = _crowdWorld.Grid;
            if (grid.Version != _pathGridVersion)
            {
                if (!RequestPathTo(_goalWorldPosition))
                {
                    StopUnit();
                    return;
                }
            }

            CrowdSimulator simulator = _crowdWorld.Simulator;
            if (!simulator.IsValidAgent(_agent.AgentId))
            {
                return;
            }

            CrowdAgent state = simulator.GetAgent(_agent.AgentId);
            Vector2 currentPos = state.Position;
            float effectiveWaypointRadius = Mathf.Max(_waypointReachRadius, _agent.CollisionRadius * 1.15f);
            float effectiveGoalRadius = Mathf.Max(_goalStopRadius, _agent.CollisionRadius * 1.2f);

            if (simulator.IsBlockedBySettledNeighbor(_agent.AgentId))
            {
                simulator.SetDesiredDirection(_agent.AgentId, Vector2.zero);
                _blockedTimer += Time.fixedDeltaTime;
                if (_blockedTimer >= _settleWaitSeconds)
                {
                    StopUnit();
                }

                return;
            }
            else if (_blockedTimer > 0f)
            {
                _blockedTimer = Mathf.Max(0f, _blockedTimer - Time.fixedDeltaTime * 2f);
            }

            int footprint = _agent.FootprintSize;
            while (_waypointIndex < _path.Count)
            {
                Vector3 wpWorld = AnchorToWorldCenter(grid, _path[_waypointIndex], footprint);
                Vector2 wpPlanar = new Vector2(wpWorld.x, wpWorld.z);
                bool isFinal = _waypointIndex == _path.Count - 1;
                float reachRadius = isFinal ? effectiveGoalRadius : effectiveWaypointRadius;

                Vector2 toWaypoint = wpPlanar - currentPos;
                float distSq = toWaypoint.sqrMagnitude;
                if (distSq <= reachRadius * reachRadius)
                {
                    _waypointIndex++;
                    continue;
                }

                if (!isFinal)
                {
                    Vector3 nextWorld = AnchorToWorldCenter(grid, _path[_waypointIndex + 1], footprint);
                    Vector2 nextPlanar = new Vector2(nextWorld.x, nextWorld.z);
                    float segLenSq = (nextPlanar - wpPlanar).sqrMagnitude;
                    if ((nextPlanar - currentPos).sqrMagnitude < segLenSq)
                    {
                        _waypointIndex++;
                        continue;
                    }
                }

                float dist = Mathf.Sqrt(distSq);
                Vector2 dir = toWaypoint / dist;

                if (isFinal)
                {
                    float slowRadius = effectiveGoalRadius * 2.5f;
                    if (dist < slowRadius)
                    {
                        dir *= Mathf.Clamp01(dist / slowRadius);
                    }
                }

                simulator.SetDesiredDirection(_agent.AgentId, dir);
                return;
            }

            StopUnit();
        }

        private void OnDrawGizmos()
        {
            if (_crowdWorld == null || _crowdWorld.Grid == null)
            {
                return;
            }

            IGridMap grid = _crowdWorld.Grid;

            if (_targetedBuilding != null)
            {
                Gizmos.color = Color.cyan;
                Vector3 from = transform.position + Vector3.up * 0.2f;
                Vector3 to = _targetedBuilding.transform.position + Vector3.up * 0.2f;
                Gizmos.DrawLine(from, to);
                return;
            }

            if (!_hasPath || _path.Count == 0)
            {
                return;
            }

            int footprint = _agent != null ? _agent.FootprintSize : 1;
            Gizmos.color = new Color(0.15f, 1f, 0.35f, 0.95f);

            for (int i = 0; i < _path.Count - 1; i++)
            {
                Vector3 p0 = AnchorToWorldCenter(grid, _path[i], footprint);
                Vector3 p1 = AnchorToWorldCenter(grid, _path[i + 1], footprint);
                p0.y = grid.SampleHeightWorld(p0.x, p0.z) + 0.2f;
                p1.y = grid.SampleHeightWorld(p1.x, p1.z) + 0.2f;
                Gizmos.DrawLine(p0, p1);
            }

            Vector3 endPos = AnchorToWorldCenter(grid, _path[_path.Count - 1], footprint);
            endPos.y = grid.SampleHeightWorld(endPos.x, endPos.z) + 0.25f;
            Gizmos.DrawWireSphere(endPos, 0.3f);
        }

        private void OrderAttackBuilding(RtsBuildingComponent building)
        {
            _hasPath = false;
            _blockedTimer = 0f;
            _path.Clear();
            _targetedBuilding = building;

            Span<int> single = stackalloc int[1];
            single[0] = _agent.AgentId;
            bool ordered = _crowdWorld.OrderApproachBuilding(single, building, _buildingAttackRange);
            Debug.Log($"[SingleUnit] Approach building '{building.name}' (range={_buildingAttackRange:F2}m): {(ordered ? "OK" : "Unreachable")}");
        }

        private bool RequestPathTo(Vector3 targetWorldPoint)
        {
            IGridMap grid = _crowdWorld.Grid;
            ClearanceMap clearance = _crowdWorld.Clearance;
            clearance.EnsureUpToDate(grid);

            int footprint = _agent.FootprintSize;
            CrowdAgent state = _crowdWorld.Simulator.GetAgent(_agent.AgentId);
            Vector3 startWorld = new Vector3(state.Position.x, 0f, state.Position.y);

            GridCoord rawStart = WorldToAnchor(grid, startWorld, footprint);
            GridCoord rawGoal = WorldToAnchor(grid, targetWorldPoint, footprint);

            if (!TryFindNearestTraversable(grid, clearance, rawStart, footprint, 6, out GridCoord startAnchor) ||
                !TryFindNearestTraversable(grid, clearance, rawGoal, footprint, 10, out GridCoord goalAnchor))
            {
                return false;
            }

            bool found = footprint <= 1
                ? _pathfinder.TryFindPath(grid, startAnchor, goalAnchor, _path)
                : _pathfinder.TryFindPath(grid, clearance, startAnchor, goalAnchor, footprint, _path);

            if (!found || _path.Count == 0)
            {
                return false;
            }

            PathSmoother.SmoothInPlace(grid, clearance, _path, footprint);

            _goalWorldPosition = AnchorToWorldCenter(grid, goalAnchor, footprint);
            _waypointIndex = _path.Count > 1 ? 1 : 0;
            _pathGridVersion = grid.Version;
            _blockedTimer = 0f;
            _hasPath = true;
            _crowdWorld.Simulator.SetSettled(_agent.AgentId, false);
            return true;
        }

        private void StopUnit()
        {
            _hasPath = false;
            _blockedTimer = 0f;
            _path.Clear();
            if (_crowdWorld != null && _agent.AgentId >= 0)
            {
                _crowdWorld.Simulator.SetSettled(_agent.AgentId, true);
            }
        }

        private static bool TryRaycastBuilding(Ray ray, out RtsBuildingComponent building)
        {
            if (Physics.Raycast(ray, out RaycastHit hit, 500f, ~0, QueryTriggerInteraction.Ignore))
            {
                RtsBuildingComponent candidate = hit.collider.GetComponentInParent<RtsBuildingComponent>();
                if (candidate != null && candidate.IsTargetable)
                {
                    building = candidate;
                    return true;
                }
            }

            building = null;
            return false;
        }

        private bool TryRaycastTerrain(Ray ray, out Vector3 hitPoint)
        {
            if (_terrainCollider != null && _terrainCollider.Raycast(ray, out RaycastHit hit, 500f))
            {
                hitPoint = hit.point;
                return true;
            }

            Plane fallbackPlane = new Plane(Vector3.up, _crowdWorld.Grid.Origin);
            if (fallbackPlane.Raycast(ray, out float enter))
            {
                hitPoint = ray.GetPoint(enter);
                return true;
            }

            hitPoint = Vector3.zero;
            return false;
        }

        private static GridCoord WorldToAnchor(IGridMap grid, Vector3 worldPos, int footprint)
        {
            return footprint <= 1
                ? grid.WorldToGrid(worldPos)
                : ClearanceMap.WorldToAnchor(grid, worldPos, footprint);
        }

        private static Vector3 AnchorToWorldCenter(IGridMap grid, GridCoord anchor, int footprint)
        {
            return footprint <= 1
                ? grid.GridToWorld(anchor)
                : ClearanceMap.AnchorToWorldCenter(grid, anchor, footprint);
        }

        private static bool TryFindNearestTraversable(
            IGridMap grid,
            ClearanceMap clearance,
            GridCoord center,
            int footprint,
            int maxRadius,
            out GridCoord result)
        {
            int cx = Mathf.Clamp(center.X, 0, grid.Width - 1);
            int cy = Mathf.Clamp(center.Y, 0, grid.Height - 1);
            if (IsAnchorTraversable(grid, clearance, cx, cy, footprint))
            {
                result = new GridCoord(cx, cy);
                return true;
            }

            int bestDistSq = int.MaxValue;
            GridCoord best = default;
            bool found = false;

            for (int r = 1; r <= maxRadius; r++)
            {
                int minX = Mathf.Max(0, cx - r);
                int maxX = Mathf.Min(grid.Width - 1, cx + r);
                int minY = Mathf.Max(0, cy - r);
                int maxY = Mathf.Min(grid.Height - 1, cy + r);

                for (int y = minY; y <= maxY; y++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        if (!IsAnchorTraversable(grid, clearance, x, y, footprint))
                        {
                            continue;
                        }

                        int dx = x - cx;
                        int dy = y - cy;
                        int distSq = dx * dx + dy * dy;
                        if (distSq < bestDistSq)
                        {
                            bestDistSq = distSq;
                            best = new GridCoord(x, y);
                            found = true;
                        }
                    }
                }

                if (found)
                {
                    result = best;
                    return true;
                }
            }

            result = default;
            return false;
        }

        private static bool IsAnchorTraversable(IGridMap grid, ClearanceMap clearance, int x, int y, int footprint)
        {
            return footprint <= 1
                ? grid.IsWalkable(x, y)
                : clearance.IsTraversable(x, y, footprint);
        }

        private static bool WasLeftMousePressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetMouseButtonDown(0);
#else
            return false;
#endif
        }

        private static Vector2 GetPointerPosition()
        {
#if ENABLE_INPUT_SYSTEM
            return Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.mousePosition;
#else
            return Vector2.zero;
#endif
        }
    }
}