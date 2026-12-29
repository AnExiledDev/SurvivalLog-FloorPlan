using System;
using System.Collections.Generic;
using FloorPlan.Core;

namespace FloorPlan.Tests;

/// <summary>
/// A flat walkable floor for the path check's tests, made of small square cells the way the game's pathfinder sees
/// the floor: a cell is walkable when a character of radius 0.2 standing on its middle stays inside the room and
/// clear of every box. Paths run between side by side cells. A path to a place it can't get to ends at the cell
/// closest to it, the way the game's partial paths do.
/// </summary>
internal sealed class PathWorld : IPathfinder
{
    public const double Radius = 0.2;
    public const double Height = 2.0;

    private readonly double _cell;
    private readonly double _y;
    private readonly int _firstX;
    private readonly int _firstZ;
    private readonly int _columns;
    private readonly int _rows;
    private readonly int[] _group;

    /// <param name="room">The room's walls; the floor runs inside them.</param>
    /// <param name="y">The floor's height.</param>
    /// <param name="cell">How wide a cell is. Cell middles sit on whole numbers of cells, so 0 is always a middle.</param>
    /// <param name="boxes">What stands on the floor.</param>
    public PathWorld(FloorRect room, double y, double cell, IEnumerable<TurnedBox> boxes)
    {
        _cell = cell;
        _y = y;
        _firstX = (int)Math.Ceiling(room.MinX / cell - 1e-9);
        _firstZ = (int)Math.Ceiling(room.MinZ / cell - 1e-9);
        _columns = (int)Math.Floor(room.MaxX / cell + 1e-9) - _firstX + 1;
        _rows = (int)Math.Floor(room.MaxZ / cell + 1e-9) - _firstZ + 1;
        _group = new int[_columns * _rows];

        var standing = new List<TurnedBox>();

        foreach (var box in boxes)
        {
            if (box.Bottom < y + Height && box.Top > y) standing.Add(box);
        }

        for (var row = 0; row < _rows; row++)
        {
            for (var column = 0; column < _columns; column++)
            {
                var (x, z) = Middle(column, row);
                var walkable = x - room.MinX >= Radius && room.MaxX - x >= Radius && z - room.MinZ >= Radius && room.MaxZ - z >= Radius;

                foreach (var box in standing)
                {
                    if (!walkable) break;

                    walkable = box.FlatDistance(x, z) >= Radius;
                }

                _group[row * _columns + column] = walkable ? 0 : -1;
            }
        }

        FindGroups();
    }

    /// <summary>How many questions were asked.</summary>
    public int Questions { get; private set; }

    public Point3? Sample(Point3 near, double radius)
    {
        Questions++;

        var height = Math.Abs(near.Y - _y);

        if (height > radius) return null;

        var flat = Math.Sqrt(radius * radius - height * height);
        var best = -1;
        var bestDistance = double.MaxValue;
        var fromColumn = Math.Max(0, (int)Math.Floor((near.X - flat) / _cell) - _firstX);
        var toColumn = Math.Min(_columns - 1, (int)Math.Ceiling((near.X + flat) / _cell) - _firstX);
        var fromRow = Math.Max(0, (int)Math.Floor((near.Z - flat) / _cell) - _firstZ);
        var toRow = Math.Min(_rows - 1, (int)Math.Ceiling((near.Z + flat) / _cell) - _firstZ);

        for (var row = fromRow; row <= toRow; row++)
        {
            for (var column = fromColumn; column <= toColumn; column++)
            {
                if (_group[row * _columns + column] < 0) continue;

                var (x, z) = Middle(column, row);
                var distance = Math.Sqrt((x - near.X) * (x - near.X) + (z - near.Z) * (z - near.Z));

                if (distance > flat || distance >= bestDistance) continue;

                best = row * _columns + column;
                bestDistance = distance;
            }
        }

        return best < 0 ? null : PointOf(best);
    }

    public PathEnd? Walk(Point3 from, Point3 to)
    {
        Questions++;

        var start = CellAt(from);

        if (start < 0 || _group[start] < 0) return null;

        var target = CellAt(to);

        if (target >= 0 && _group[target] == _group[start]) return new PathEnd(true, PointOf(target));

        var group = _group[start];
        var best = start;
        var bestDistance = double.MaxValue;

        for (var i = 0; i < _group.Length; i++)
        {
            if (_group[i] != group) continue;

            var at = PointOf(i);
            var distance = (at.X - to.X) * (at.X - to.X) + (at.Z - to.Z) * (at.Z - to.Z);

            if (distance >= bestDistance) continue;

            best = i;
            bestDistance = distance;
        }

        return new PathEnd(false, PointOf(best));
    }

    public bool IsWalkable(double x, double z)
    {
        var cell = CellAt(new Point3(x, _y, z));

        return cell >= 0 && _group[cell] >= 0;
    }

    private void FindGroups()
    {
        var next = 1;
        var queue = new Queue<int>();

        for (var i = 0; i < _group.Length; i++)
        {
            if (_group[i] != 0) continue;

            _group[i] = next;
            queue.Enqueue(i);

            while (queue.Count > 0)
            {
                var cell = queue.Dequeue();
                var row = cell / _columns;
                var column = cell % _columns;

                Spread(queue, column - 1, row, next);
                Spread(queue, column + 1, row, next);
                Spread(queue, column, row - 1, next);
                Spread(queue, column, row + 1, next);
            }

            next++;
        }
    }

    private void Spread(Queue<int> queue, int column, int row, int group)
    {
        if (column < 0 || row < 0 || column >= _columns || row >= _rows) return;

        var cell = row * _columns + column;

        if (_group[cell] != 0) return;

        _group[cell] = group;
        queue.Enqueue(cell);
    }

    private int CellAt(Point3 point)
    {
        var column = (int)Math.Round(point.X / _cell) - _firstX;
        var row = (int)Math.Round(point.Z / _cell) - _firstZ;

        return column < 0 || row < 0 || column >= _columns || row >= _rows ? -1 : row * _columns + column;
    }

    private (double X, double Z) Middle(int column, int row) => ((column + _firstX) * _cell, (row + _firstZ) * _cell);

    private Point3 PointOf(int cell)
    {
        var (x, z) = Middle(cell % _columns, cell / _columns);

        return new Point3(x, _y, z);
    }
}
