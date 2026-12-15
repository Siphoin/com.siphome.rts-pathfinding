using System;
using Siphome.RtsPathfinding.Grid;

namespace Siphome.RtsPathfinding.Pathfinding
{
    /// <summary>
    /// Fixed-capacity zero-GC LRU cache of reusable <see cref="FlowField"/> instances keyed by
    /// target anchor (or building footprint) and discrete unit footprint size.
    /// </summary>
    public sealed class FlowFieldCache
    {
        private struct CacheEntry
        {
            public FlowField Field;
            public GridCoord TargetAnchor;
            public int TargetSizeX;
            public int TargetSizeY;
            public int FootprintSize;
            public int LastUsedTick;
            public bool Occupied;
        }

        private readonly FlowFieldGenerator _generator;
        private readonly CacheEntry[] _entries;
        private int _tickCounter;

        /// <summary>
        /// Gets the maximum number of distinct flow fields cached simultaneously.
        /// </summary>
        public int Capacity => _entries.Length;

        /// <summary>
        /// Gets the cumulative number of up-to-date cache hits.
        /// </summary>
        public int CacheHits { get; private set; }

        /// <summary>
        /// Gets the cumulative number of cache misses or stale grid rebuilds.
        /// </summary>
        public int CacheMisses { get; private set; }

        /// <summary>
        /// Initializes a new <see cref="FlowFieldCache"/>.
        /// </summary>
        /// <param name="maxCachedFields">Maximum number of pooled flow fields (e.g. 16).</param>
        /// <param name="initialCellCapacity">Initial cell capacity for the internal generator.</param>
        public FlowFieldCache(int maxCachedFields = 16, int initialCellCapacity = 256)
        {
            if (maxCachedFields <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxCachedFields), "Cache capacity must be positive.");
            }

            _generator = new FlowFieldGenerator(initialCellCapacity);
            _entries = new CacheEntry[maxCachedFields];
        }

        /// <summary>
        /// Retrieves an up-to-date cached <see cref="FlowField"/> for a single target anchor or generates one in place.
        /// </summary>
        /// <param name="grid">Navigation grid.</param>
        /// <param name="clearance">Clearance cache required when <paramref name="footprintSize"/> is greater than 1.</param>
        /// <param name="targetAnchor">Target bottom-left anchor cell.</param>
        /// <param name="footprintSize">Discrete square footprint size in cells (1 for 1x1, 2 for 2x2).</param>
        /// <param name="flowField">Resolved up-to-date flow field if generation succeeded.</param>
        /// <returns>True if a valid flow field was obtained; otherwise false.</returns>
        public bool TryGetOrBuild(
            IGridMap grid,
            ClearanceMap clearance,
            GridCoord targetAnchor,
            int footprintSize,
            out FlowField flowField)
        {
            return TryGetOrBuildInternal(grid, clearance, targetAnchor, 0, 0, footprintSize, out flowField);
        }

        /// <summary>
        /// Retrieves an up-to-date cached multi-source perimeter <see cref="FlowField"/> around a rectangular building footprint
        /// so attacking units approach the nearest accessible wall face from any direction.
        /// </summary>
        /// <param name="grid">Navigation grid.</param>
        /// <param name="clearance">Clearance cache required when <paramref name="unitFootprintSize"/> is greater than 1.</param>
        /// <param name="buildingMinCell">Bottom-left grid coordinate of the building footprint.</param>
        /// <param name="buildingSizeX">Building width in cells.</param>
        /// <param name="buildingSizeY">Building height in cells.</param>
        /// <param name="unitFootprintSize">Attacker unit square footprint size in cells.</param>
        /// <param name="flowField">Resolved perimeter flow field.</param>
        /// <returns>True if at least one perimeter cell is reachable; otherwise false.</returns>
        public bool TryGetOrBuildForFootprint(
            IGridMap grid,
            ClearanceMap clearance,
            GridCoord buildingMinCell,
            int buildingSizeX,
            int buildingSizeY,
            int unitFootprintSize,
            out FlowField flowField)
        {
            if (buildingSizeX <= 0 || buildingSizeY <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(buildingSizeX), "Building footprint dimensions must be positive.");
            }

            return TryGetOrBuildInternal(grid, clearance, buildingMinCell, buildingSizeX, buildingSizeY, unitFootprintSize, out flowField);
        }

        /// <summary>
        /// Invalidates all cached entries while keeping their underlying <see cref="FlowField"/> buffers pooled.
        /// </summary>
        public void Clear()
        {
            for (int i = 0; i < _entries.Length; i++)
            {
                _entries[i].Occupied = false;
                _entries[i].LastUsedTick = 0;
            }

            _tickCounter = 0;
            CacheHits = 0;
            CacheMisses = 0;
        }

        private bool TryGetOrBuildInternal(
            IGridMap grid,
            ClearanceMap clearance,
            GridCoord anchor,
            int targetSizeX,
            int targetSizeY,
            int footprintSize,
            out FlowField flowField)
        {
            if (grid == null)
            {
                throw new ArgumentNullException(nameof(grid));
            }

            if (footprintSize < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(footprintSize), "Footprint size must be at least 1.");
            }

            if (footprintSize > 1 && clearance == null)
            {
                throw new ArgumentNullException(nameof(clearance));
            }

            int matchIndex = -1;
            int evictIndex = 0;
            int oldestTick = int.MaxValue;

            for (int i = 0; i < _entries.Length; i++)
            {
                if (_entries[i].Occupied &&
                    _entries[i].TargetAnchor == anchor &&
                    _entries[i].TargetSizeX == targetSizeX &&
                    _entries[i].TargetSizeY == targetSizeY &&
                    _entries[i].FootprintSize == footprintSize)
                {
                    matchIndex = i;
                    break;
                }

                if (!_entries[i].Occupied)
                {
                    if (oldestTick != -1)
                    {
                        evictIndex = i;
                        oldestTick = -1;
                    }
                }
                else if (oldestTick != -1 && _entries[i].LastUsedTick < oldestTick)
                {
                    oldestTick = _entries[i].LastUsedTick;
                    evictIndex = i;
                }
            }

            if (matchIndex >= 0)
            {
                ref CacheEntry hit = ref _entries[matchIndex];
                if (hit.Field.GridVersion == grid.Version)
                {
                    hit.LastUsedTick = NextTick();
                    CacheHits++;
                    flowField = hit.Field;
                    return true;
                }

                if (!GenerateInto(grid, clearance, anchor, targetSizeX, targetSizeY, footprintSize, hit.Field))
                {
                    hit.Occupied = false;
                    flowField = null;
                    return false;
                }

                hit.LastUsedTick = NextTick();
                CacheMisses++;
                flowField = hit.Field;
                return true;
            }

            ref CacheEntry slot = ref _entries[evictIndex];
            if (slot.Field == null)
            {
                slot.Field = new FlowField(grid.CellCount);
            }

            if (!GenerateInto(grid, clearance, anchor, targetSizeX, targetSizeY, footprintSize, slot.Field))
            {
                flowField = null;
                return false;
            }

            slot.TargetAnchor = anchor;
            slot.TargetSizeX = targetSizeX;
            slot.TargetSizeY = targetSizeY;
            slot.FootprintSize = footprintSize;
            slot.LastUsedTick = NextTick();
            slot.Occupied = true;
            CacheMisses++;
            flowField = slot.Field;
            return true;
        }

        private bool GenerateInto(
            IGridMap grid,
            ClearanceMap clearance,
            GridCoord anchor,
            int targetSizeX,
            int targetSizeY,
            int footprintSize,
            FlowField targetField)
        {
            if (targetSizeX <= 0 || targetSizeY <= 0)
            {
                return footprintSize <= 1
                    ? _generator.Generate(grid, anchor, targetField)
                    : _generator.Generate(grid, clearance, anchor, footprintSize, targetField);
            }

            // Collect all traversable KxK unit anchors touching the four outer edges of the building footprint.
            int maxPerimeter = (targetSizeX + targetSizeY + footprintSize * 2) * 2 + 4;
            Span<GridCoord> seeds = maxPerimeter <= 128 ? stackalloc GridCoord[maxPerimeter] : new GridCoord[maxPerimeter];
            int count = CollectPerimeterAnchors(anchor, targetSizeX, targetSizeY, footprintSize, seeds);
            return _generator.GenerateMultiTarget(grid, clearance, seeds.Slice(0, count), footprintSize, targetField);
        }

        private static int CollectPerimeterAnchors(
            GridCoord minCell,
            int sizeX,
            int sizeY,
            int unitFootprint,
            Span<GridCoord> buffer)
        {
            int count = 0;
            int minAnchorX = minCell.X - unitFootprint;
            int maxAnchorX = minCell.X + sizeX;
            int minAnchorY = minCell.Y - unitFootprint;
            int maxAnchorY = minCell.Y + sizeY;

            // Bottom and top faces.
            for (int x = minAnchorX + 1; x < maxAnchorX; x++)
            {
                buffer[count++] = new GridCoord(x, minAnchorY);
                buffer[count++] = new GridCoord(x, maxAnchorY);
            }

            // Left and right faces.
            for (int y = minAnchorY + 1; y < maxAnchorY; y++)
            {
                buffer[count++] = new GridCoord(minAnchorX, y);
                buffer[count++] = new GridCoord(maxAnchorX, y);
            }

            // Four outer corners for diagonal melee access.
            buffer[count++] = new GridCoord(minAnchorX, minAnchorY);
            buffer[count++] = new GridCoord(maxAnchorX, minAnchorY);
            buffer[count++] = new GridCoord(minAnchorX, maxAnchorY);
            buffer[count++] = new GridCoord(maxAnchorX, maxAnchorY);

            return count;
        }

        private int NextTick()
        {
            if (_tickCounter == int.MaxValue)
            {
                for (int i = 0; i < _entries.Length; i++)
                {
                    _entries[i].LastUsedTick = 0;
                }

                _tickCounter = 1;
                return _tickCounter;
            }

            return ++_tickCounter;
        }
    }
}