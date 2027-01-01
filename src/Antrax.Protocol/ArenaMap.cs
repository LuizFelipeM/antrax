namespace Antrax.Protocol;

/// <summary>
/// Shared Kiln map. Collision, spawns, and client drawing read these values.
/// Bomb sites are placed in <see cref="BombRules"/>.
/// </summary>
public static class ArenaMap
{
    public const double WidthMeters = 64;
    public const double DepthMeters = 42;
    public const double HalfWidthMeters = WidthMeters / 2;
    public const double HalfDepthMeters = DepthMeters / 2;
    public const double CellMeters = 1;
    public const int GridColumns = 64;
    public const int GridRows = 42;
    public const double ConquerSpawnX = -28;
    public const double ProtectSpawnX = 26;
    public const double CoverHeightMeters = 3.6;
    public const double WallThicknessMeters = 0.6;
    public const double WallHeightMeters = 1.8;
    public const double WallHalfThicknessMeters = WallThicknessMeters / 2;
    public static double CollisionRadiusMeters => Characters.HitboxRadiusMeters;
    public const double CameraYawDegrees = 45;
    public const double CameraPitchDownDegrees = 36;
    public const double CameraHeightMeters = 21.5;
    public const double CameraViewHeightMeters = 13.25;

    public static readonly double[] SlotY = [-3, 0, 3];

    /// <summary>
    /// Occupancy grid. Row 0 is the north edge at y = 20. Column 0 is the west edge at x = -32.
    /// '#' is wall and '.' is floor.
    /// </summary>
    public static readonly string[] Occupancy =
    [
        "################################################################",
        "##..............#.................................#####....#####",
        "##..............#.........#.......................#####....#####",
        "##..............#.........#.......................#####....#####",
        "##........................#.......................#####....#####",
        "##.....############################...............#........#####",
        "##.....................................#####............#..#####",
        "##......................................................#..#####",
        "##................#######...............................#..#####",
        "##................#..........................#.............#####",
        "##................#..........................#....#........#####",
        "##................#...............................#####....#####",
        "##.....#################...##############....##########....#####",
        "##.....#################...##############....##########....#####",
        "##...........#####..................#####....##########....#####",
        "##...........#####..................#............######....#####",
        "##...........#####..................#............######.......##",
        "##...............................##.#......#.....######.......##",
        "##.........................................#..................##",
        "##...................#####.................#..................##",
        "##...........................#................................##",
        "##...........................#................#...............##",
        "##...........................#......#.........#...............##",
        "##...........................#......#.........#..######.......##",
        "##...........#####..............#...#............######.......##",
        "##...........#####..................#............######....#####",
        "##...........#####..................#####....##########....#####",
        "##.....##################################....##########....#####",
        "##.....##################################....##########....#####",
        "##...........##########################################....#####",
        "##...........###############....##................#........#####",
        "##...........###############...............................#####",
        "##...........###############............................#..#####",
        "##...........###############............#####...........#..#####",
        "##...........###############............................#..#####",
        "##............##############....##................#........#####",
        "##..............................##....#.......#...#####....#####",
        "#############.......#...........##....#.......#...#####....#####",
        "#############.......#...####....##....#.......#...#####....#####",
        "#############.......#...........##................#####....#####",
        "################################################################",
        "################################################################",
    ];

    /// <summary>
    /// Wall cells connected to the map border. These are the outer shell, including extra thickness.
    /// </summary>
    private static readonly bool[,] OuterShell = BuildOuterShell();

    /// <summary>
    /// Every wall cell, including the outer shell, merged into axis-aligned boxes.
    /// </summary>
    public static IReadOnlyList<MapBox> CollisionWalls { get; } = MergeWalls(WallSet.All);

    /// <summary>
    /// Outer-shell wall cells, including extra thickness beyond the 0.6 m rim.
    /// </summary>
    public static IReadOnlyList<MapBox> ShellWalls { get; } = MergeWalls(WallSet.Shell);

    /// <summary>
    /// Interior walls drawn at cover height. The outer shell stays at outer-wall height.
    /// </summary>
    public static IReadOnlyList<MapBox> InteriorWalls { get; } = MergeWalls(WallSet.Interior);

    /// <summary>
    /// Maps screen-relative WASD intent onto the map under the fixed camera yaw.
    /// W points up the screen, D points right, S down, and A left.
    /// Returns a unit vector, or zero when no direction is held.
    /// </summary>
    public static (double X, double Y) ScreenRelativeMove(bool w, bool a, bool s, bool d)
    {
        var up = (w ? 1 : 0) - (s ? 1 : 0);
        var right = (d ? 1 : 0) - (a ? 1 : 0);
        if (up == 0 && right == 0)
        {
            return (0, 0);
        }

        var yaw = CameraYawDegrees * Math.PI / 180;
        var sin = Math.Sin(yaw);
        var cos = Math.Cos(yaw);
        var x = Snap(-sin * up + cos * right);
        var y = Snap(-cos * up - sin * right);
        var length = Math.Sqrt((x * x) + (y * y));
        return (x / length, y / length);
    }

    private static double Snap(double value)
    {
        return Math.Abs(value) < 1e-12 ? 0 : value;
    }

    public static double SpawnXForSide(string side)
    {
        return side == LobbySides.Protect ? ProtectSpawnX : ConquerSpawnX;
    }

    public static bool IsInsideWalls(double x, double y)
    {
        return x >= -HalfWidthMeters
            && x <= HalfWidthMeters
            && y >= -HalfDepthMeters
            && y <= HalfDepthMeters;
    }

    public static bool IsInsideCover(double x, double y)
    {
        foreach (var wall in CollisionWalls)
        {
            if (x >= wall.MinX && x <= wall.MaxX && y >= wall.MinY && y <= wall.MaxY)
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsBlocked(double x, double y)
    {
        return !IsInsideWalls(x, y) || IsInsideCover(x, y);
    }

    /// <summary>
    /// True when a movement circle of <see cref="CollisionRadiusMeters"/> overlaps a drawn outer wall or a Kiln wall,
    /// or when that circle is not on the interior side of the outer walls.
    /// Touching a face is allowed. The drawn outer walls are 0.6 m thick and centered on the map edge.
    /// </summary>
    public static bool IsBodyBlocked(double x, double y)
    {
        return !CircleFitsInsideWalls(x, y) || CircleOverlapsWall(x, y);
    }

    public static (double X, double Y) ResolveMove(double fromX, double fromY, double toX, double toY)
    {
        if (!IsBodyBlocked(toX, toY))
        {
            return (toX, toY);
        }

        if (!IsBodyBlocked(toX, fromY))
        {
            return (toX, fromY);
        }

        if (!IsBodyBlocked(fromX, toY))
        {
            return (fromX, toY);
        }

        return (fromX, fromY);
    }

    public static bool CircleFitsInsideWallsPublic(double x, double y)
    {
        return CircleFitsInsideWalls(x, y);
    }

    public static bool TryCell(double x, double y, out int column, out int row)
    {
        column = (int)Math.Floor(x + HalfWidthMeters);
        row = (int)Math.Floor(HalfDepthMeters - y);
        return column >= 0 && column < GridColumns && row >= 0 && row < GridRows;
    }

    public static (double X, double Y) CellCenter(int column, int row)
    {
        return (-HalfWidthMeters + column + (CellMeters / 2), HalfDepthMeters - row - (CellMeters / 2));
    }

    private static bool CircleFitsInsideWalls(double x, double y)
    {
        var insetX = HalfWidthMeters - WallHalfThicknessMeters - CollisionRadiusMeters;
        var insetY = HalfDepthMeters - WallHalfThicknessMeters - CollisionRadiusMeters;
        const double touchEpsilon = 1e-9;
        return x >= -insetX - touchEpsilon
            && x <= insetX + touchEpsilon
            && y >= -insetY - touchEpsilon
            && y <= insetY + touchEpsilon;
    }

    private static bool CircleOverlapsWall(double x, double y)
    {
        foreach (var wall in CollisionWalls)
        {
            if (CircleOverlapsBox(x, y, wall.MinX, wall.MaxX, wall.MinY, wall.MaxY))
            {
                return true;
            }
        }

        return false;
    }

    private static bool CircleOverlapsBox(
        double x,
        double y,
        double minX,
        double maxX,
        double minY,
        double maxY)
    {
        var closestX = Math.Clamp(x, minX, maxX);
        var closestY = Math.Clamp(y, minY, maxY);
        var dx = x - closestX;
        var dy = y - closestY;
        const double touchEpsilon = 1e-9;
        return (dx * dx) + (dy * dy) < (CollisionRadiusMeters * CollisionRadiusMeters) - touchEpsilon;
    }

    private static MapBox[] MergeWalls(WallSet set)
    {
        if (Occupancy.Length != GridRows || Occupancy.Any(row => row.Length != GridColumns))
        {
            throw new InvalidOperationException("Kiln occupancy must be 42 rows of 64 cells.");
        }

        var visited = new bool[GridRows, GridColumns];
        var boxes = new List<MapBox>();
        for (var row = 0; row < GridRows; row++)
        {
            for (var column = 0; column < GridColumns; column++)
            {
                if (visited[row, column] || !Includes(column, row, set))
                {
                    continue;
                }

                var width = 1;
                while (column + width < GridColumns
                    && Includes(column + width, row, set)
                    && !visited[row, column + width])
                {
                    width++;
                }

                var height = 1;
                var grow = true;
                while (row + height < GridRows && grow)
                {
                    for (var offset = 0; offset < width; offset++)
                    {
                        if (!Includes(column + offset, row + height, set)
                            || visited[row + height, column + offset])
                        {
                            grow = false;
                            break;
                        }
                    }

                    if (grow)
                    {
                        height++;
                    }
                }

                for (var fillRow = row; fillRow < row + height; fillRow++)
                {
                    for (var fillColumn = column; fillColumn < column + width; fillColumn++)
                    {
                        visited[fillRow, fillColumn] = true;
                    }
                }

                var minX = -HalfWidthMeters + column;
                var maxX = minX + width;
                var maxY = HalfDepthMeters - row;
                var minY = maxY - height;
                boxes.Add(new MapBox(minX, maxX, minY, maxY));
            }
        }

        return [.. boxes];
    }

    private static bool Includes(int column, int row, WallSet set)
    {
        if (Occupancy[row][column] != '#')
        {
            return false;
        }

        return set switch
        {
            WallSet.All => true,
            WallSet.Shell => OuterShell[row, column],
            WallSet.Interior => !OuterShell[row, column],
            _ => false,
        };
    }

    private static bool[,] BuildOuterShell()
    {
        var shell = new bool[GridRows, GridColumns];
        var queue = new Queue<(int Column, int Row)>();
        for (var row = 0; row < GridRows; row++)
        {
            for (var column = 0; column < GridColumns; column++)
            {
                if (Occupancy[row][column] != '#')
                {
                    continue;
                }

                if (row == 0 || row == GridRows - 1 || column == 0 || column == GridColumns - 1)
                {
                    shell[row, column] = true;
                    queue.Enqueue((column, row));
                }
            }
        }

        while (queue.Count > 0)
        {
            var (column, row) = queue.Dequeue();
            foreach (var (nextColumn, nextRow) in new[] { (column + 1, row), (column - 1, row), (column, row + 1), (column, row - 1) })
            {
                if (nextColumn < 0 || nextColumn >= GridColumns || nextRow < 0 || nextRow >= GridRows)
                {
                    continue;
                }

                if (shell[nextRow, nextColumn] || Occupancy[nextRow][nextColumn] != '#')
                {
                    continue;
                }

                shell[nextRow, nextColumn] = true;
                queue.Enqueue((nextColumn, nextRow));
            }
        }

        return shell;
    }

    private enum WallSet
    {
        All,
        Shell,
        Interior,
    }
}
