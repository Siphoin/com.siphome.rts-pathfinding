using Siphome.RtsPathfinding.Avoidance;
using UnityEngine;

namespace Siphome.RtsPathfinding.Components
{
    /// <summary>
    /// Drives Unity <see cref="Animator"/> idle and run parameters from the planar velocity
    /// and settled state of a sibling <see cref="RtsAgentComponent"/> without per-frame GC allocations.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RtsAgentComponent))]
    public sealed class RtsUnitAnimator : MonoBehaviour
    {
        [Header("References (Auto-Resolved If Null)")]
        [SerializeField]
        private Animator _animator;

        [SerializeField]
        private RtsCrowdWorld _crowdWorld;

        [Header("Animator Parameters")]
        [SerializeField]
        private string _isRunningParameter = "IsRunning";

        [SerializeField]
        private string _speedParameter = "Speed";

        [SerializeField]
        private bool _normalizeSpeed;

        [SerializeField, Min(0f)]
        private float _speedDampTime = 0.08f;

        [Header("Idle / Run Hysteresis")]
        [SerializeField, Min(0.01f)]
        private float _startRunSpeed = 0.35f;

        [SerializeField, Min(0f)]
        private float _stopRunSpeed = 0.15f;

        private RtsAgentComponent _agent;
        private int _isRunningHash;
        private int _speedHash;
        private bool _hasIsRunningParam;
        private bool _hasSpeedParam;
        private bool _isRunning;

        /// <summary>
        /// Gets a value indicating whether the unit is currently considered running.
        /// </summary>
        public bool IsRunning => _isRunning;

        private void Awake()
        {
            _agent = GetComponent<RtsAgentComponent>();
            if (_animator == null)
            {
                _animator = GetComponentInChildren<Animator>();
            }

            CacheParameterHashes();
        }

        private void Start()
        {
            if (_crowdWorld == null)
            {
                _crowdWorld = RtsCrowdWorld.Current;
            }

            DetectControllerParameters();
        }

        private void LateUpdate()
        {
            if (_animator == null || !_animator.isActiveAndEnabled)
            {
                return;
            }

            RtsCrowdWorld world = _crowdWorld != null ? _crowdWorld : RtsCrowdWorld.Current;
            if (world == null || world.Simulator == null)
            {
                return;
            }

            int agentId = _agent.AgentId;
            if (agentId < 0 || !world.Simulator.IsValidAgent(agentId))
            {
                return;
            }

            CrowdAgent state = world.Simulator.GetAgent(agentId);
            float speed = state.Velocity.magnitude;

            if (state.IsSettled && speed < _startRunSpeed)
            {
                _isRunning = false;
            }
            else if (_isRunning)
            {
                if (speed <= _stopRunSpeed)
                {
                    _isRunning = false;
                }
            }
            else if (speed >= _startRunSpeed)
            {
                _isRunning = true;
            }

            if (_hasIsRunningParam)
            {
                _animator.SetBool(_isRunningHash, _isRunning);
            }

            if (_hasSpeedParam)
            {
                float paramValue = _normalizeSpeed && state.MaxSpeed > 0.01f
                    ? Mathf.Clamp01(speed / state.MaxSpeed)
                    : speed;

                if (_speedDampTime > 0f)
                {
                    _animator.SetFloat(_speedHash, paramValue, _speedDampTime, Time.deltaTime);
                }
                else
                {
                    _animator.SetFloat(_speedHash, paramValue);
                }
            }
        }

        /// <summary>
        /// Recomputes cached parameter hashes and scans the attached <see cref="Animator"/> controller.
        /// </summary>
        public void RefreshAnimatorParameters()
        {
            CacheParameterHashes();
            DetectControllerParameters();
        }

        private void CacheParameterHashes()
        {
            _isRunningHash = string.IsNullOrEmpty(_isRunningParameter) ? 0 : Animator.StringToHash(_isRunningParameter);
            _speedHash = string.IsNullOrEmpty(_speedParameter) ? 0 : Animator.StringToHash(_speedParameter);
        }

        private void DetectControllerParameters()
        {
            _hasIsRunningParam = false;
            _hasSpeedParam = false;

            if (_animator == null || _animator.runtimeAnimatorController == null)
            {
                return;
            }

            int paramCount = _animator.parameterCount;
            for (int i = 0; i < paramCount; i++)
            {
                AnimatorControllerParameter param = _animator.GetParameter(i);
                if (param.nameHash == _isRunningHash && param.type == AnimatorControllerParameterType.Bool)
                {
                    _hasIsRunningParam = true;
                }
                else if (param.nameHash == _speedHash && param.type == AnimatorControllerParameterType.Float)
                {
                    _hasSpeedParam = true;
                }
            }
        }
    }
}