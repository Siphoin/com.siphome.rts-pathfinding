using System.Collections.Generic;
using Siphome.RtsPathfinding;
using Siphome.RtsPathfinding.Components;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace RtsPathfindingSandbox
{
    /// <summary>
    /// Click-to-move and click-to-attack-building tester commanding all active scene units
    /// through <see cref="RtsCrowdWorld"/> rank-and-file formations.
    /// </summary>
    public sealed class SquadClickMoveTester : MonoBehaviour
    {
        [SerializeField]
        private RtsCrowdWorld _crowdWorld;

        [SerializeField]
        private Terrain _sceneTerrain;

        [SerializeField, Min(0.1f)]
        private float _buildingAttackRange = 0.35f;

        private readonly List<RtsAgentComponent> _units = new List<RtsAgentComponent>(32);
        private int[] _unitIdsBuffer = new int[32];

        private Camera _mainCamera;
        private TerrainCollider _terrainCollider;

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
        }

        private void Start()
        {
            RtsAgentComponent[] found = FindObjectsByType<RtsAgentComponent>(FindObjectsSortMode.None);
            for (int i = 0; i < found.Length; i++)
            {
                if (!found[i].IsKinematic)
                {
                    _units.Add(found[i]);
                }
            }

            if (_unitIdsBuffer.Length < _units.Count)
            {
                _unitIdsBuffer = new int[_units.Count];
            }
        }

        private void Update()
        {
            if (_mainCamera == null || _crowdWorld == null || !WasLeftMousePressed())
            {
                return;
            }

            Ray ray = _mainCamera.ScreenPointToRay(GetPointerPosition());
            int count = CollectActiveIds();
            if (count == 0)
            {
                return;
            }

            if (Physics.Raycast(ray, out RaycastHit buildingHit, 500f, ~0, QueryTriggerInteraction.Ignore))
            {
                RtsBuildingComponent building = buildingHit.collider.GetComponentInParent<RtsBuildingComponent>();
                if (building != null && building.IsTargetable)
                {
                    _crowdWorld.OrderApproachBuilding(new System.ReadOnlySpan<int>(_unitIdsBuffer, 0, count), building, _buildingAttackRange);
                    return;
                }
            }

            if (TryRaycastTerrain(ray, out Vector3 hitPoint))
            {
                _crowdWorld.OrderMove(new System.ReadOnlySpan<int>(_unitIdsBuffer, 0, count), hitPoint);
            }
        }

        private int CollectActiveIds()
        {
            int count = 0;
            for (int i = 0; i < _units.Count; i++)
            {
                RtsAgentComponent unit = _units[i];
                if (unit != null && unit.isActiveAndEnabled && unit.AgentId >= 0)
                {
                    _unitIdsBuffer[count++] = unit.AgentId;
                }
            }

            return count;
        }

        private bool TryRaycastTerrain(Ray ray, out Vector3 hitPoint)
        {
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