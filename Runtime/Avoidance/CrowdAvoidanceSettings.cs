using System;
using UnityEngine;

namespace Siphome.RtsPathfinding.Avoidance
{
    /// <summary>
    /// Tunable parameters controlling local steering, turn rate, crowd separation, and obstacle repulsion.
    /// </summary>
    [Serializable]
    public sealed class CrowdAvoidanceSettings
    {
        [SerializeField, Min(0.1f)]
        private float _acceleration = 16f;

        [SerializeField, Min(0f)]
        private float _maxTurnDegreesPerSecond = 400f;

        [SerializeField, Min(0f)]
        private float _separationWeight = 1.5f;

        [SerializeField, Min(0f)]
        private float _tangentialBias = 0.55f;

        [SerializeField, Min(0f)]
        private float _neighborPadding = 0.08f;

        [SerializeField, Min(0f)]
        private float _wallAvoidanceMargin = 0.25f;

        [SerializeField, Min(0f)]
        private float _wallAvoidanceWeight = 1.5f;

        [SerializeField, Range(1, 4)]
        private int _solverIterations = 2;

        [SerializeField, Range(0f, 1f)]
        private float _overlapResolutionStiffness = 0.85f;

        /// <summary>
        /// Gets or sets the linear acceleration used to steer velocity toward the target velocity.
        /// </summary>
        public float Acceleration
        {
            get => _acceleration;
            set => _acceleration = Mathf.Max(0.1f, value);
        }

        /// <summary>
        /// Gets or sets the maximum angular turn rate of velocity in degrees per second (0 for unlimited).
        /// </summary>
        public float MaxTurnDegreesPerSecond
        {
            get => _maxTurnDegreesPerSecond;
            set => _maxTurnDegreesPerSecond = Mathf.Max(0f, value);
        }

        /// <summary>
        /// Gets or sets the weight applied to radial separation forces between nearby agents.
        /// </summary>
        public float SeparationWeight
        {
            get => _separationWeight;
            set => _separationWeight = Mathf.Max(0f, value);
        }

        /// <summary>
        /// Gets or sets the lateral steering bias used to break head-on movement deadlocks.
        /// </summary>
        public float TangentialBias
        {
            get => _tangentialBias;
            set => _tangentialBias = Mathf.Max(0f, value);
        }

        /// <summary>
        /// Gets or sets extra detection distance beyond combined agent radii for smooth avoidance.
        /// </summary>
        public float NeighborPadding
        {
            get => _neighborPadding;
            set => _neighborPadding = Mathf.Max(0f, value);
        }

        /// <summary>
        /// Gets or sets extra margin outside blocked grid cells that triggers soft wall repulsion.
        /// </summary>
        public float WallAvoidanceMargin
        {
            get => _wallAvoidanceMargin;
            set => _wallAvoidanceMargin = Mathf.Max(0f, value);
        }

        /// <summary>
        /// Gets or sets the weight applied to soft repulsion away from blocked grid cells.
        /// </summary>
        public float WallAvoidanceWeight
        {
            get => _wallAvoidanceWeight;
            set => _wallAvoidanceWeight = Mathf.Max(0f, value);
        }

        /// <summary>
        /// Gets or sets the number of hard depenetration iterations executed each simulation step.
        /// </summary>
        public int SolverIterations
        {
            get => _solverIterations;
            set => _solverIterations = Mathf.Clamp(value, 1, 4);
        }

        /// <summary>
        /// Gets or sets the positional correction factor [0, 1] applied when resolving overlapping agents.
        /// </summary>
        public float OverlapResolutionStiffness
        {
            get => _overlapResolutionStiffness;
            set => _overlapResolutionStiffness = Mathf.Clamp01(value);
        }
    }
}