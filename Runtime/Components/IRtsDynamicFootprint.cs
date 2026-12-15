namespace Siphome.RtsPathfinding.Components
{
    /// <summary>
    /// Internal contract for runtime components whose grid footprint tracks transform movement in <see cref="RtsCrowdWorld"/>.
    /// </summary>
    internal interface IRtsDynamicFootprint
    {
        /// <summary>
        /// Gets or sets the swap-remove slot index inside <see cref="RtsCrowdWorld"/>.
        /// </summary>
        int BoundListIndex { get; set; }

        /// <summary>
        /// Updates grid occupancy if the owning Transform moved to a different cell.
        /// </summary>
        void SyncIfTransformMoved();
    }
}