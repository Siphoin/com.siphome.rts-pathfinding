using System.Text;
using Siphome.RtsPathfinding;
using Siphome.RtsPathfinding.Avoidance;
using Siphome.RtsPathfinding.Grid;
using Siphome.RtsPathfinding.Pathfinding;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace RtsPathfindingSandbox
{
    /// <summary>
    /// Collects structured text telemetry from <see cref="RtsCrowdWorld"/> during live playtesting
    /// so crowd behavior, stalls, overlaps, and obstacle interactions can be inspected without video.
    /// </summary>
    public sealed class SandboxTelemetryLogger : MonoBehaviour
    {
        [Header("Dependencies")]
        [SerializeField]
        private RtsCrowdWorld _crowdWorld;

        [Header("Capture Settings")]
        [SerializeField]
        private bool _autoCapture = true;

        [SerializeField, Min(0.25f)]
        private float _captureIntervalSeconds = 1f;

        [SerializeField, Min(4)]
        private int _maxBufferedSnapshots = 30;

        [SerializeField]
        private float _stallSpeedThreshold = 0.25f;

        private readonly StringBuilder _sessionLog = new StringBuilder(8192);
        private readonly StringBuilder _snapshotBuilder = new StringBuilder(1024);

        private float _captureTimer;
        private float _targetElapsed;
        private int _lastGridVersion = -1;
        private GridCoord _lastTarget;
        private bool _lastHadTarget;
        private int _snapshotCount;
        private string _liveHudSummary = "Telemetry initializing...";

        private void Awake()
        {
            if (_crowdWorld == null && !TryGetComponent(out _crowdWorld))
            {
                Debug.LogError($"{nameof(SandboxTelemetryLogger)} requires an {nameof(RtsCrowdWorld)} reference.", this);
                enabled = false;
            }
        }

        private void Update()
        {
            if (_crowdWorld == null || _crowdWorld.Grid == null)
            {
                return;
            }

            TrackStateTransitions();

            if (_crowdWorld.HasActiveTarget)
            {
                _targetElapsed += Time.deltaTime;
            }

            if (WasSnapshotHotkeyPressed())
            {
                CaptureAndPrintSnapshot(true);
            }

            if (_autoCapture)
            {
                _captureTimer += Time.deltaTime;
                if (_captureTimer >= _captureIntervalSeconds)
                {
                    _captureTimer = 0f;
                    CaptureAndPrintSnapshot(false);
                }
            }
        }

        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(12f, 12f, 520f, 155f), GUI.skin.box);
            GUILayout.Label("RTS Pathfinding Telemetry (LMB: Move | RMB: 2x2 Obstacle | Space: Snapshot)");
            GUILayout.Label(_liveHudSummary);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Snapshot -> Console & Clipboard"))
            {
                CaptureAndPrintSnapshot(true);
            }

            if (GUILayout.Button("Copy Full Session Log"))
            {
                GUIUtility.systemCopyBuffer = _sessionLog.ToString();
                Debug.Log($"[Telemetry] Copied full session log ({_sessionLog.Length} chars) to clipboard.");
            }

            if (GUILayout.Button("Clear Log"))
            {
                _sessionLog.Clear();
                _snapshotCount = 0;
            }

            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private void TrackStateTransitions()
        {
            IGridMap grid = _crowdWorld.Grid;
            if (grid.Version != _lastGridVersion)
            {
                int blockedCount = CountBlockedCells(grid);
                if (_lastGridVersion != -1)
                {
                    AppendEvent($"Grid mutated: v{_lastGridVersion} -> v{grid.Version} (Blocked: {blockedCount}/{grid.CellCount})");
                }

                _lastGridVersion = grid.Version;
            }

            bool hasTarget = _crowdWorld.HasActiveTarget;
            GridCoord target = _crowdWorld.CurrentTarget;
            if (hasTarget != _lastHadTarget || (hasTarget && target != _lastTarget))
            {
                _lastHadTarget = hasTarget;
                _lastTarget = target;
                _targetElapsed = 0f;

                if (hasTarget)
                {
                    AppendEvent($"Target changed -> ({target.X}, {target.Y})");
                }
            }
        }

        private void AppendEvent(string message)
        {
            if (_sessionLog.Length > 32768)
            {
                _sessionLog.Clear();
                _snapshotCount = 0;
            }

            _sessionLog.Append("[EVENT t=").Append(Time.time.ToString("F2")).Append("s] ").AppendLine(message);
        }

        private void CaptureAndPrintSnapshot(bool copyAndLogToConsole)
        {
            IGridMap grid = _crowdWorld.Grid;
            CrowdSimulator simulator = _crowdWorld.Simulator;
            FlowField flowField = _crowdWorld.CurrentFlowField;

            int count = simulator.ActiveCount;
            int blockedCells = CountBlockedCells(grid);

            Vector2 targetWorld = Vector2.zero;
            if (_crowdWorld.HasActiveTarget)
            {
                Vector3 tw = grid.GridToWorld(_crowdWorld.CurrentTarget);
                targetWorld = new Vector2(tw.x, tw.z);
            }

            float stopRadius = _crowdWorld.AgentStopRadius;
            float minDist = float.MaxValue;
            float maxDist = 0f;
            float sumDist = 0f;
            float sumSpeed = 0f;
            float maxSpeed = 0f;

            int arrivedCount = 0;
            int movingCount = 0;
            int stalledOutsideCount = 0;
            int inWallCount = 0;
            int unreachableCellCount = 0;
            int backwardsPushCount = 0;

            int furthestId = -1;
            float furthestDist = -1f;
            int stalledId = -1;
            float stalledDist = -1f;

            for (int i = 0; i < count; i++)
            {
                int id = simulator.GetAgentIdAtDenseIndex(i);
                CrowdAgent agent = simulator.GetAgentAtDenseIndex(i);

                float speed = agent.Velocity.magnitude;
                sumSpeed += speed;
                if (speed > maxSpeed)
                {
                    maxSpeed = speed;
                }

                GridCoord cell = grid.WorldToGrid(new Vector3(agent.Position.x, 0f, agent.Position.y));
                if (!grid.InBounds(cell) || !grid.IsWalkable(cell.X, cell.Y))
                {
                    inWallCount++;
                }

                if (_crowdWorld.HasActiveTarget)
                {
                    if (!flowField.IsReachable(cell.X, cell.Y))
                    {
                        unreachableCellCount++;
                    }

                    float dist = Vector2.Distance(agent.Position, targetWorld);
                    if (dist < minDist) minDist = dist;
                    if (dist > maxDist) maxDist = dist;
                    sumDist += dist;

                    if (dist > furthestDist)
                    {
                        furthestDist = dist;
                        furthestId = id;
                    }

                    if (agent.IsSettled || dist <= stopRadius)
                    {
                        arrivedCount++;
                    }
                    else if (speed < _stallSpeedThreshold)
                    {
                        stalledOutsideCount++;
                        if (dist > stalledDist)
                        {
                            stalledDist = dist;
                            stalledId = id;
                        }
                    }
                    else
                    {
                        movingCount++;
                    }

                    if (agent.DesiredDirection.sqrMagnitude > 0.01f && speed > 0.1f)
                    {
                        float dot = Vector2.Dot(agent.Velocity / speed, agent.DesiredDirection);
                        if (dot < -0.2f)
                        {
                            backwardsPushCount++;
                        }
                    }
                }
            }

            ComputePairwiseOverlaps(simulator, out int overlapCount, out float maxOverlapDepth, out float minPairClearance);

            float avgDist = count > 0 ? sumDist / count : 0f;
            float avgSpeed = count > 0 ? sumSpeed / count : 0f;
            if (count == 0 || !_crowdWorld.HasActiveTarget)
            {
                minDist = 0f;
            }

            _snapshotBuilder.Clear();
            _snapshotBuilder.Append("[SNAP t=").Append(Time.time.ToString("F2"))
                .Append("s dtTarget=").Append(_targetElapsed.ToString("F2"))
                .Append("s | Grid ").Append(grid.Width).Append('x').Append(grid.Height)
                .Append(" v").Append(grid.Version)
                .Append(" Blk:").Append(blockedCells).Append('/').Append(grid.CellCount)
                .Append(" | Target:(").Append(_crowdWorld.CurrentTarget.X).Append(',').Append(_crowdWorld.CurrentTarget.Y)
                .Append(") FFv:").Append(flowField.GridVersion).AppendLine("]");

            _snapshotBuilder.Append("  Agents:").Append(count)
                .Append(" | Arrived:").Append(arrivedCount)
                .Append(" | Moving:").Append(movingCount)
                .Append(" | StalledOut:").Append(stalledOutsideCount)
                .Append(" | InWall:").Append(inWallCount)
                .Append(" | Unreach:").Append(unreachableCellCount).AppendLine();

            _snapshotBuilder.Append("  Overlaps:").Append(overlapCount)
                .Append(" (MaxDepth:").Append(maxOverlapDepth.ToString("F3"))
                .Append("m) | MinEdgeGap:").Append(minPairClearance.ToString("F3"))
                .Append("m | BackPush:").Append(backwardsPushCount).AppendLine();

            _snapshotBuilder.Append("  Dist(min/avg/max): ")
                .Append(minDist.ToString("F2")).Append('/')
                .Append(avgDist.ToString("F2")).Append('/')
                .Append(maxDist.ToString("F2"))
                .Append("m | Speed(avg/max): ")
                .Append(avgSpeed.ToString("F2")).Append('/')
                .Append(maxSpeed.ToString("F2")).AppendLine("m/s");

            if (furthestId >= 0)
            {
                AppendAgentDetail(_snapshotBuilder, "Furthest", simulator.GetAgent(furthestId), furthestId, grid, flowField, targetWorld);
            }

            if (stalledId >= 0 && stalledId != furthestId)
            {
                AppendAgentDetail(_snapshotBuilder, "Stalled", simulator.GetAgent(stalledId), stalledId, grid, flowField, targetWorld);
            }

            _liveHudSummary =
                $"Arrived:{arrivedCount}/{count} | Stalled:{stalledOutsideCount} | Overlaps:{overlapCount} (MaxDepth:{maxOverlapDepth:F3}) | InWall:{inWallCount}\n" +
                $"Dist(avg/max): {avgDist:F2}/{maxDist:F2}m | Speed(avg): {avgSpeed:F2}m/s | BackPush:{backwardsPushCount}";

            if (_snapshotCount >= _maxBufferedSnapshots)
            {
                _sessionLog.Clear();
                _snapshotCount = 0;
            }

            _sessionLog.Append(_snapshotBuilder);
            _snapshotCount++;

            if (copyAndLogToConsole)
            {
                string report = _snapshotBuilder.ToString();
                GUIUtility.systemCopyBuffer = report;
                Debug.Log(report);
            }
        }

        private static void AppendAgentDetail(
            StringBuilder sb,
            string label,
            CrowdAgent agent,
            int id,
            IGridMap grid,
            FlowField flowField,
            Vector2 targetWorld)
        {
            GridCoord cell = flowField.FootprintSize <= 1
                ? grid.WorldToGrid(new Vector3(agent.Position.x, 0f, agent.Position.y))
                : ClearanceMap.WorldToAnchor(grid, new Vector3(agent.Position.x, 0f, agent.Position.y), flowField.FootprintSize);
            Vector2 flowDir = flowField.GetDirection(cell.X, cell.Y);
            float dist = Vector2.Distance(agent.Position, targetWorld);

            sb.Append("  ").Append(label).Append(" #").Append(id)
                .Append(" pos=(").Append(agent.Position.x.ToString("F2")).Append(',').Append(agent.Position.y.ToString("F2"))
                .Append(") cell=(").Append(cell.X).Append(',').Append(cell.Y)
                .Append(") walk=").Append(grid.IsWalkable(cell.X, cell.Y))
                .Append(" vel=(").Append(agent.Velocity.x.ToString("F2")).Append(',').Append(agent.Velocity.y.ToString("F2"))
                .Append(") flow=(").Append(flowDir.x.ToString("F2")).Append(',').Append(flowDir.y.ToString("F2"))
                .Append(") dist=").Append(dist.ToString("F2")).AppendLine("m");
        }

        private static void ComputePairwiseOverlaps(
            CrowdSimulator simulator,
            out int overlapCount,
            out float maxOverlapDepth,
            out float minEdgeGap)
        {
            overlapCount = 0;
            maxOverlapDepth = 0f;
            minEdgeGap = float.MaxValue;

            int count = simulator.ActiveCount;
            if (count < 2)
            {
                minEdgeGap = 0f;
                return;
            }

            for (int i = 0; i < count; i++)
            {
                CrowdAgent a = simulator.GetAgentAtDenseIndex(i);
                for (int j = i + 1; j < count; j++)
                {
                    CrowdAgent b = simulator.GetAgentAtDenseIndex(j);
                    float dist = Vector2.Distance(a.Position, b.Position);
                    float edgeGap = dist - (a.Radius + b.Radius);

                    if (edgeGap < minEdgeGap)
                    {
                        minEdgeGap = edgeGap;
                    }

                    if (edgeGap < -0.005f)
                    {
                        overlapCount++;
                        float depth = -edgeGap;
                        if (depth > maxOverlapDepth)
                        {
                            maxOverlapDepth = depth;
                        }
                    }
                }
            }
        }

        private static int CountBlockedCells(IGridMap grid)
        {
            int blocked = 0;
            int total = grid.CellCount;
            for (int i = 0; i < total; i++)
            {
                if (!grid.IsWalkableByIndex(i))
                {
                    blocked++;
                }
            }

            return blocked;
        }

        private static bool WasSnapshotHotkeyPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKeyDown(KeyCode.Space);
#else
            return false;
#endif
        }
    }
}