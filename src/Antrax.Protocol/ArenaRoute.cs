namespace Antrax.Protocol;

/// <summary>
/// Shared walks around Kiln walls. Harness clients and tests follow these waypoints.
/// </summary>
public static class ArenaRoute
{
    private const double SampleMeters = 0.15;
    private const double ClearanceMeters = 0.05;

    /// <summary>
    /// Returns waypoints from the current point to the goal, ending at the goal.
    /// A clear straight line returns only the goal.
    /// </summary>
    public static IReadOnlyList<(double X, double Y)> Waypoints(double fromX, double fromY, double toX, double toY)
    {
        if (ArenaMap.IsBodyBlocked(toX, toY))
        {
            var open = NearestOpen(toX, toY);
            toX = open.X;
            toY = open.Y;
        }

        if (Clear(fromX, fromY, toX, toY))
        {
            return [(toX, toY)];
        }

        var cells = CellPath(fromX, fromY, toX, toY);
        if (cells.Count == 0)
        {
            return [(toX, toY)];
        }

        var raw = new List<(double X, double Y)>();
        foreach (var (column, row) in cells)
        {
            var center = ArenaMap.CellCenter(column, row);
            if (BombRules.Distance(fromX, fromY, center.X, center.Y) > 0.35)
            {
                raw.Add(center);
            }
        }

        raw.Add((toX, toY));
        return raw;
    }

    public static bool HasPath(double fromX, double fromY, double toX, double toY)
    {
        if (ArenaMap.IsBodyBlocked(fromX, fromY))
        {
            return false;
        }

        if (!ArenaMap.IsBodyBlocked(toX, toY) && Clear(fromX, fromY, toX, toY))
        {
            return true;
        }

        return CellPath(fromX, fromY, toX, toY).Count > 0;
    }

    public static bool Clear(double fromX, double fromY, double toX, double toY)
    {
        var dx = toX - fromX;
        var dy = toY - fromY;
        var length = Math.Sqrt((dx * dx) + (dy * dy));
        if (length <= 0)
        {
            return !ArenaMap.IsBodyBlocked(fromX, fromY);
        }

        var steps = Math.Max(1, (int)Math.Ceiling(length / SampleMeters));
        for (var step = 0; step <= steps; step++)
        {
            var t = step / (double)steps;
            if (ArenaMap.IsBodyBlocked(fromX + (dx * t), fromY + (dy * t)))
            {
                return false;
            }
        }

        return true;
    }

    private static List<(int Column, int Row)> CellPath(double fromX, double fromY, double toX, double toY)
    {
        if (!TryWalkableCell(fromX, fromY, out var startColumn, out var startRow)
            || !TryWalkableCell(toX, toY, out var goalColumn, out var goalRow))
        {
            return [];
        }

        var open = new PriorityQueue<(int Column, int Row), double>();
        var cameFrom = new Dictionary<(int Column, int Row), (int Column, int Row)>();
        var cost = new Dictionary<(int Column, int Row), double> { [(startColumn, startRow)] = 0 };
        open.Enqueue((startColumn, startRow), Heuristic(startColumn, startRow, goalColumn, goalRow));

        while (open.Count > 0)
        {
            var current = open.Dequeue();
            if (current.Column == goalColumn && current.Row == goalRow)
            {
                return Reconstruct(cameFrom, current);
            }

            foreach (var (nextColumn, nextRow) in Neighbors(current.Column, current.Row))
            {
                var next = (nextColumn, nextRow);
                var nextCost = cost[current] + 1;
                if (cost.TryGetValue(next, out var known) && nextCost >= known)
                {
                    continue;
                }

                cost[next] = nextCost;
                cameFrom[next] = current;
                open.Enqueue(next, nextCost + Heuristic(nextColumn, nextRow, goalColumn, goalRow));
            }
        }

        return [];
    }

    private static List<(int Column, int Row)> Reconstruct(
        Dictionary<(int Column, int Row), (int Column, int Row)> cameFrom,
        (int Column, int Row) current)
    {
        var path = new List<(int Column, int Row)> { current };
        while (cameFrom.TryGetValue(current, out var previous))
        {
            current = previous;
            path.Add(current);
        }

        path.Reverse();
        return path;
    }

    private static IEnumerable<(int Column, int Row)> Neighbors(int column, int row)
    {
        foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
        {
            var nextColumn = column + dx;
            var nextRow = row + dy;
            if (nextColumn < 0 || nextColumn >= ArenaMap.GridColumns || nextRow < 0 || nextRow >= ArenaMap.GridRows)
            {
                continue;
            }

            var (x, y) = ArenaMap.CellCenter(nextColumn, nextRow);
            if (!ArenaMap.IsBodyBlocked(x, y))
            {
                yield return (nextColumn, nextRow);
            }
        }
    }

    private static bool TryWalkableCell(double x, double y, out int column, out int row)
    {
        if (ArenaMap.TryCell(x, y, out column, out row))
        {
            var (centerX, centerY) = ArenaMap.CellCenter(column, row);
            if (!ArenaMap.IsBodyBlocked(centerX, centerY))
            {
                return true;
            }
        }

        var best = double.PositiveInfinity;
        var found = false;
        column = 0;
        row = 0;
        for (var searchRow = 0; searchRow < ArenaMap.GridRows; searchRow++)
        {
            for (var searchColumn = 0; searchColumn < ArenaMap.GridColumns; searchColumn++)
            {
                var (centerX, centerY) = ArenaMap.CellCenter(searchColumn, searchRow);
                if (ArenaMap.IsBodyBlocked(centerX, centerY))
                {
                    continue;
                }

                var dx = centerX - x;
                var dy = centerY - y;
                var distance = (dx * dx) + (dy * dy);
                if (distance < best)
                {
                    best = distance;
                    column = searchColumn;
                    row = searchRow;
                    found = true;
                }
            }
        }

        return found;
    }

    private static (double X, double Y) NearestOpen(double x, double y)
    {
        if (!ArenaMap.IsBodyBlocked(x, y))
        {
            return (x, y);
        }

        if (!TryWalkableCell(x, y, out var column, out var row))
        {
            return (x, y);
        }

        return ArenaMap.CellCenter(column, row);
    }

    private static double Heuristic(int column, int row, int goalColumn, int goalRow)
    {
        return Math.Abs(column - goalColumn) + Math.Abs(row - goalRow) + ClearanceMeters;
    }
}
