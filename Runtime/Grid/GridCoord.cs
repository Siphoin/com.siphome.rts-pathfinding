using System;

namespace Siphome.RtsPathfinding.Grid
{
    /// <summary>
    /// Represents an immutable 2D integer coordinate on the navigation grid.
    /// </summary>
    public readonly struct GridCoord : IEquatable<GridCoord>
    {
        /// <summary>
        /// Gets the horizontal grid index along the world X axis.
        /// </summary>
        public int X { get; }

        /// <summary>
        /// Gets the vertical grid index along the world Z axis.
        /// </summary>
        public int Y { get; }

        /// <summary>
        /// Initializes a new instance of <see cref="GridCoord"/>.
        /// </summary>
        /// <param name="x">Horizontal grid coordinate.</param>
        /// <param name="y">Vertical grid coordinate.</param>
        public GridCoord(int x, int y)
        {
            X = x;
            Y = y;
        }

        /// <summary>
        /// Determines whether this coordinate equals another <see cref="GridCoord"/>.
        /// </summary>
        /// <param name="other">Coordinate to compare with.</param>
        /// <returns>True if both X and Y match; otherwise false.</returns>
        public bool Equals(GridCoord other)
        {
            return X == other.X && Y == other.Y;
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is GridCoord other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            return HashCode.Combine(X, Y);
        }

        /// <inheritdoc />
        public override string ToString()
        {
            return $"({X}, {Y})";
        }

        /// <summary>
        /// Checks equality between two grid coordinates.
        /// </summary>
        /// <param name="left">Left operand.</param>
        /// <param name="right">Right operand.</param>
        /// <returns>True if coordinates are equal.</returns>
        public static bool operator ==(GridCoord left, GridCoord right)
        {
            return left.Equals(right);
        }

        /// <summary>
        /// Checks inequality between two grid coordinates.
        /// </summary>
        /// <param name="left">Left operand.</param>
        /// <param name="right">Right operand.</param>
        /// <returns>True if coordinates differ.</returns>
        public static bool operator !=(GridCoord left, GridCoord right)
        {
            return !left.Equals(right);
        }
    }
}