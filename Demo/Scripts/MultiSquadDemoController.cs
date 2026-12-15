using System.Text;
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
    /// Spawns Footman (1x1), Knight (2x2), and Hero prefabs, issues independent or mixed multi-squad orders,
    /// and collects compact per-squad and <see cref="FlowFieldCache"/> telemetry.
    /// </summary>
    public sealed class MultiSquadDemoController : MonoBehaviour
    {
        private enum SelectionMode : byte
        {
            FootmenOnly = 1,
            KnightsOnly = 2,
            MixedAll = 3
        }

        private static readonly Rect HudRect = new Rect(12f, 12f, 590f, 165f);

        [Header("Dependencies")]
        [SerializeField]
        private RtsCrowdWorld _crowdWorld;

        [SerializeField]
        private Terrain _sceneTerrain;

        [Header("Generated Prefabs (Assets/DemoAssets/Prefabs)")]
        [SerializeField]
        private RtsAgentComponent _footmanPrefab;

        [SerializeField]
        private RtsAgentComponent _knightPrefab;

        [SerializeField]
        private RtsAgentComponent _heroPrefab;

        [Header("Squad Sizes")]
        [SerializeField, Min(1)]
        private int _footmanCount = 12;

        [SerializeField, Min(1)]
        private int _knightCount = 10;

        [Header("Telemetry")]
        [SerializeField, Min(0.25f)]
        private float _snapshotInterval = 1.5f;

        private readonly StringBuilder _sessionLog = new StringBuilder(4096);
        private readonly StringBuilder _snapshotBuilder = new StringBuilder(512);

        private Camera _mainCamera;
        private TerrainCollider _terrainCollider;

        private int[] _footmanIds;
        private int[] _knightIds;
        private int[] _allSquadIds;
        private int _heroId = -1;

        private SelectionMode _selection = SelectionMode.MixedAll;
        private float _snapshotTimer;
        private string _hudLine = "Initializing...";

        private void Awake()
        {
            _mainCamera = Camera.main;

            if (_sceneTerrain == null)
            {
                _sceneTerrain = Terrain.activeTerrain;
            }

            if (_sceneTerrain != null)
            {
                _sceneTerrain.TryGetComponent(out _terrainCollider);
            }

            if (_crowdWorld == null && !TryGetComponent(out _crowdWorld))
            {
                _crowdWorld = RtsCrowdWorld.Current;
            }

            if (_crowdWorld == null || _footmanPrefab == null || _knightPrefab == null || _heroPrefab == null)
            {
                Debug.LogError($"{nameof(MultiSquadDemoController)} requires RtsCrowdWorld and Footman/Knight/Hero prefabs.", this);
                enabled = false;
                return;
            }

            _crowdWorld.EnsureInitialized();
        }

        private void Start()
        {
            SpawnAllUnits();
            TriggerCrossTrafficScenario();
        }

        private void Update()
        {
            HandleHeroInput();
            HandleSquadCommands();

            _snapshotTimer += Time.deltaTime;
            if (_snapshotTimer >= _snapshotInterval)
            {
                _snapshotTimer = 0f;
                CaptureSnapshot(logToConsole: false);
            }
        }

        private void OnGUI()
        {
            GUILayout.BeginArea(HudRect, GUI.skin.box);
            GUILayout.Label($"Selection: [{_selection}]  (1: Footmen 1x1 | 2: Knights 2x2 | 3: Mixed | E: Cross-Test | S: Stop | WASD: Hero)");
            GUILayout.Label("LMB Terrain: Move Selected (Click near Hero to Surround) | Space: Snapshot");
            GUILayout.Label(_hudLine);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Cross-Test (E)"))
            {
                TriggerCrossTrafficScenario();
            }

            if (GUILayout.Button("Copy Compact Log"))
            {
                CaptureSnapshot(logToConsole: false);
                GUIUtility.systemCopyBuffer = _sessionLog.ToString();
                Debug.Log($"[MultiSquad] Copied compact log ({_sessionLog.Length} chars) to clipboard.");
            }

            if (GUILayout.Button("Clear"))
            {
                _sessionLog.Clear();
            }

            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private void SpawnAllUnits()
        {
            IGridMap grid = _crowdWorld.Grid;
            ClearanceMap clearance = _crowdWorld.Clearance;
            clearance.EnsureUpToDate(grid);

            GridCoord heroAnchor = FindWalkableAnchor(grid, clearance, new GridCoord(grid.Width / 2, grid.Height / 2), 2);
            Vector3 heroPos = ClearanceMap.AnchorToWorldCenter(grid, heroAnchor, 2);
            heroPos.y = grid.SampleHeightWorld(heroPos.x, heroPos.z);
            RtsAgentComponent heroComp = Instantiate(_heroPrefab, heroPos, Quaternion.identity, transform);
            heroComp.BindWorld(_crowdWorld);
            _heroId = heroComp.AgentId;

            _footmanIds = SpawnSquad(_footmanPrefab, _footmanCount, new GridCoord(Mathf.RoundToInt(grid.Width * 0.16f), Mathf.RoundToInt(grid.Height * 0.22f)), 1, 0.75f);
            _knightIds = SpawnSquad(_knightPrefab, _knightCount, new GridCoord(Mathf.RoundToInt(grid.Width * 0.82f), Mathf.RoundToInt(grid.Height * 0.22f)), 2, 1.15f);

            _allSquadIds = new int[_footmanIds.Length + _knightIds.Length];
            _footmanIds.CopyTo(_allSquadIds, 0);
            _knightIds.CopyTo(_allSquadIds, _footmanIds.Length);
        }

        private int[] SpawnSquad(
            RtsAgentComponent prefab,
            int count,
            GridCoord preferredAnchor,
            int footprint,
            float spacing)
        {
            IGridMap grid = _crowdWorld.Grid;
            ClearanceMap clearance = _crowdWorld.Clearance;
            GridCoord anchor = FindWalkableAnchor(grid, clearance, preferredAnchor, footprint);
            Vector3 center = footprint <= 1
                ? grid.GridToWorld(anchor)
                : ClearanceMap.AnchorToWorldCenter(grid, anchor, footprint);

            int[] ids = new int[count];
            int cols = Mathf.CeilToInt(Mathf.Sqrt(count));

            for (int i = 0; i < count; i++)
            {
                int col = i % cols;
                int row = i / cols;
                float ox = (col - (cols - 1) * 0.5f) * spacing;
                float oz = (row - (cols - 1) * 0.5f) * spacing;
                Vector3 spawnPos = new Vector3(center.x + ox, grid.SampleHeightWorld(center.x + ox, center.z + oz), center.z + oz);

                RtsAgentComponent unit = Instantiate(prefab, spawnPos, Quaternion.identity, transform);
                unit.BindWorld(_crowdWorld);
                ids[i] = unit.AgentId;
            }

            return ids;
        }

        private void TriggerCrossTrafficScenario()
        {
            IGridMap grid = _crowdWorld.Grid;
            Vector3 northEast = grid.GridToWorld(new GridCoord(Mathf.RoundToInt(grid.Width * 0.80f), Mathf.RoundToInt(grid.Height * 0.78f)));
            Vector3 northWest = grid.GridToWorld(new GridCoord(Mathf.RoundToInt(grid.Width * 0.20f), Mathf.RoundToInt(grid.Height * 0.78f)));

            _crowdWorld.OrderMove(_footmanIds, northEast);
            _crowdWorld.OrderMove(_knightIds, northWest);
            AppendEvent("Cross-Test: Footmen(1x1) -> NE, Knights(2x2) -> NW");
        }

        private void HandleHeroInput()
        {
            if (_heroId < 0 || !_crowdWorld.Simulator.IsValidAgent(_heroId))
            {
                return;
            }

            Vector2 axes = ReadWasdAxes();
            if (axes.sqrMagnitude > 1f)
            {
                axes.Normalize();
            }

            _crowdWorld.Simulator.SetDesiredDirection(_heroId, axes);
        }

        private void HandleSquadCommands()
        {
            if (WasKeyPressed(KeyCode.Alpha1)) _selection = SelectionMode.FootmenOnly;
            if (WasKeyPressed(KeyCode.Alpha2)) _selection = SelectionMode.KnightsOnly;
            if (WasKeyPressed(KeyCode.Alpha3)) _selection = SelectionMode.MixedAll;
            if (WasKeyPressed(KeyCode.E)) TriggerCrossTrafficScenario();
            if (WasKeyPressed(KeyCode.S))
            {
                _crowdWorld.OrderStop(GetSelectedIds());
                AppendEvent($"Stop -> {_selection}");
            }

            if (WasKeyPressed(KeyCode.Space))
            {
                CaptureSnapshot(logToConsole: true);
            }

            if (_mainCamera == null || !WasLeftMousePressed())
            {
                return;
            }

            Vector2 pointerPos = GetPointerPosition();
            Vector2 guiPos = new Vector2(pointerPos.x, Screen.height - pointerPos.y);
            if (HudRect.Contains(guiPos))
            {
                return;
            }

            if (!TryRaycastTerrain(pointerPos, out Vector3 hitPoint))
            {
                return;
            }

            int[] selected = GetSelectedIds();
            CrowdAgent hero = _crowdWorld.Simulator.GetAgent(_heroId);
            if (Vector2.Distance(new Vector2(hitPoint.x, hitPoint.z), hero.Position) <= 1.5f)
            {
                _crowdWorld.OrderSurround(selected, _heroId);
                AppendEvent($"Surround Hero -> {_selection}");
            }
            else
            {
                _crowdWorld.OrderMove(selected, hitPoint);
                GridCoord cell = _crowdWorld.Grid.WorldToGrid(hitPoint);
                AppendEvent($"Move {_selection} -> ({cell.X},{cell.Y})");
            }
        }

        private int[] GetSelectedIds()
        {
            return _selection switch
            {
                SelectionMode.FootmenOnly => _footmanIds,
                SelectionMode.KnightsOnly => _knightIds,
                _ => _allSquadIds
            };
        }

        private void AppendEvent(string text)
        {
            if (_sessionLog.Length > 12000)
            {
                _sessionLog.Clear();
            }

            _sessionLog.Append("[EV t=").Append(Time.time.ToString("F1")).Append("s] ").AppendLine(text);
        }

        private void CaptureSnapshot(bool logToConsole)
        {
            IGridMap grid = _crowdWorld.Grid;
            CrowdSimulator sim = _crowdWorld.Simulator;
            FlowFieldCache cache = _crowdWorld.FlowFieldCache;

            CollectSquadStats(_footmanIds, grid, sim, out int fSettled, out int fWall, out float fAvgSpd, out int fOverlaps, out float fMaxDepth);
            CollectSquadStats(_knightIds, grid, sim, out int kSettled, out int kWall, out float kAvgSpd, out int kOverlaps, out float kMaxDepth);
            ComputeCrossSquadOverlaps(_footmanIds, _knightIds, sim, out int crossOverlaps, out float minCrossGap);

            _snapshotBuilder.Clear();
            _snapshotBuilder.Append("[MS t=").Append(Time.time.ToString("F1"))
                .Append("s | Grid v").Append(grid.Version)
                .Append(" | FF Cache H:").Append(cache.CacheHits).Append(" M:").Append(cache.CacheMisses).AppendLine("]");

            _snapshotBuilder.Append("  F(1x1): Set=").Append(fSettled).Append('/').Append(_footmanIds.Length)
                .Append(" Wall=").Append(fWall)
                .Append(" Spd=").Append(fAvgSpd.ToString("F2"))
                .Append(" Ovl=").Append(fOverlaps).Append('(').Append(fMaxDepth.ToString("F3")).AppendLine(")");

            _snapshotBuilder.Append("  K(2x2): Set=").Append(kSettled).Append('/').Append(_knightIds.Length)
                .Append(" Wall=").Append(kWall)
                .Append(" Spd=").Append(kAvgSpd.ToString("F2"))
                .Append(" Ovl=").Append(kOverlaps).Append('(').Append(kMaxDepth.ToString("F3")).AppendLine(")");

            _snapshotBuilder.Append("  F<->K: Ovl=").Append(crossOverlaps)
                .Append(" MinGap=").Append(minCrossGap.ToString("F3")).AppendLine("m");

            _hudLine =
                $"F(1x1) Set:{fSettled}/{_footmanIds.Length} Spd:{fAvgSpd:F2} Ovl:{fOverlaps} | " +
                $"K(2x2) Set:{kSettled}/{_knightIds.Length} Spd:{kAvgSpd:F2} Ovl:{kOverlaps} | " +
                $"Cache H:{cache.CacheHits}/M:{cache.CacheMisses}";

            if (_sessionLog.Length > 12000)
            {
                _sessionLog.Clear();
            }

            _sessionLog.Append(_snapshotBuilder);

            if (logToConsole)
            {
                string text = _snapshotBuilder.ToString();
                GUIUtility.systemCopyBuffer = text;
                Debug.Log(text);
            }
        }

        private static void CollectSquadStats(
            int[] ids,
            IGridMap grid,
            CrowdSimulator sim,
            out int settled,
            out int inWall,
            out float avgSpeed,
            out int overlaps,
            out float maxDepth)
        {
            settled = 0;
            inWall = 0;
            overlaps = 0;
            maxDepth = 0f;
            float sumSpeed = 0f;

            for (int i = 0; i < ids.Length; i++)
            {
                CrowdAgent a = sim.GetAgent(ids[i]);
                if (a.IsSettled) settled++;
                sumSpeed += a.Velocity.magnitude;

                GridCoord cell = grid.WorldToGrid(new Vector3(a.Position.x, 0f, a.Position.y));
                if (!grid.IsWalkable(cell.X, cell.Y)) inWall++;

                for (int j = i + 1; j < ids.Length; j++)
                {
                    CrowdAgent b = sim.GetAgent(ids[j]);
                    float gap = Vector2.Distance(a.Position, b.Position) - (a.Radius + b.Radius);
                    if (gap < -0.005f)
                    {
                        overlaps++;
                        float d = -gap;
                        if (d > maxDepth) maxDepth = d;
                    }
                }
            }

            avgSpeed = ids.Length > 0 ? sumSpeed / ids.Length : 0f;
        }

        private static void ComputeCrossSquadOverlaps(
            int[] squadA,
            int[] squadB,
            CrowdSimulator sim,
            out int overlaps,
            out float minGap)
        {
            overlaps = 0;
            minGap = float.MaxValue;

            for (int i = 0; i < squadA.Length; i++)
            {
                CrowdAgent a = sim.GetAgent(squadA[i]);
                for (int j = 0; j < squadB.Length; j++)
                {
                    CrowdAgent b = sim.GetAgent(squadB[j]);
                    float gap = Vector2.Distance(a.Position, b.Position) - (a.Radius + b.Radius);
                    if (gap < minGap) minGap = gap;
                    if (gap < -0.005f) overlaps++;
                }
            }

            if (minGap == float.MaxValue) minGap = 0f;
        }

        private static GridCoord FindWalkableAnchor(IGridMap grid, ClearanceMap clearance, GridCoord preferred, int footprint)
        {
            int cx = Mathf.Clamp(preferred.X, 0, grid.Width - 1);
            int cy = Mathf.Clamp(preferred.Y, 0, grid.Height - 1);

            for (int r = 0; r <= 16; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        int x = cx + dx;
                        int y = cy + dy;
                        if (footprint <= 1 ? grid.IsWalkable(x, y) : clearance.IsTraversable(x, y, footprint))
                        {
                            return new GridCoord(x, y);
                        }
                    }
                }
            }

            return new GridCoord(cx, cy);
        }

        private bool TryRaycastTerrain(Vector2 screenPos, out Vector3 hitPoint)
        {
            Ray ray = _mainCamera.ScreenPointToRay(screenPos);
            if (_terrainCollider != null && _terrainCollider.Raycast(ray, out RaycastHit hit, 500f))
            {
                hitPoint = hit.point;
                return true;
            }

            Plane fallback = new Plane(Vector3.up, _crowdWorld.Grid.Origin);
            if (fallback.Raycast(ray, out float enter))
            {
                hitPoint = ray.GetPoint(enter);
                return true;
            }

            hitPoint = Vector3.zero;
            return false;
        }

        private static Vector2 ReadWasdAxes()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            if (kb == null) return Vector2.zero;
            float x = (kb.dKey.isPressed || kb.rightArrowKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed || kb.leftArrowKey.isPressed ? 1f : 0f);
            float y = (kb.wKey.isPressed || kb.upArrowKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed || kb.downArrowKey.isPressed ? 1f : 0f);
            return new Vector2(x, y);
#elif ENABLE_LEGACY_INPUT_MANAGER
            return new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
#else
            return Vector2.zero;
#endif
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

        private static bool WasKeyPressed(KeyCode code)
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            if (kb == null) return false;
            return code switch
            {
                KeyCode.Alpha1 => kb.digit1Key.wasPressedThisFrame,
                KeyCode.Alpha2 => kb.digit2Key.wasPressedThisFrame,
                KeyCode.Alpha3 => kb.digit3Key.wasPressedThisFrame,
                KeyCode.E => kb.eKey.wasPressedThisFrame,
                KeyCode.S => kb.sKey.wasPressedThisFrame,
                KeyCode.Space => kb.spaceKey.wasPressedThisFrame,
                _ => false
            };
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKeyDown(code);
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