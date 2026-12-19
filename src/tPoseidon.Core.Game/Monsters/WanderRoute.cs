using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Monsters;

public readonly record struct RouteLeg(int FromX, int FromY, int ToX, int ToY, double StartDistance, double EndDistance);

public sealed record WanderRoute(int DestinationX, int DestinationY, double Length, IReadOnlyList<(int X, int Y)> Points)
{
    public const int MaxWaypoints = 128;
    public const int FreeDestinationRadius = 24;
    public const int BlockedStartRadius = 32;
    public const int FreeDestinationCandidates = 6;

    private const int HeuristicWeight = 2;

    private const int ReplacementColumnOffset = 1;
    private static readonly int[] ReplacementRowOffsets = { 0, 1, -1, 2, -2, 3 };

    public static WanderRoute? Find(ZoneGeometry geometry, int fromX, int fromY, int toX, int toY) =>
        Route(PathCells.Of(geometry), fromX, fromY, toX, toY, keepsPoint: false, nearestFree: false);

    public static WanderRoute? FindToPoint(ZoneGeometry geometry, int fromX, int fromY, int toX, int toY) =>
        Route(PathCells.Of(geometry), fromX, fromY, toX, toY, keepsPoint: true, nearestFree: false);

    public static WanderRoute? FindToApproachPoint(ZoneGeometry geometry, int fromX, int fromY, int toX, int toY) =>
        Route(PathCells.Of(geometry), fromX, fromY, toX, toY, keepsPoint: true, nearestFree: true);

    public static IReadOnlyList<(int X, int Y)>? FindWaypoints(ZoneGeometry geometry, int fromX, int fromY, int toX, int toY) =>
        Waypoints(PathCells.Of(geometry), fromX, fromY, toX, toY);

    public static WanderRoute? Find(PathInfo mover, int fromX, int fromY, int toX, int toY) =>
        (mover ?? throw new ArgumentNullException(nameof(mover))).Move(fromX, fromY, toX, toY, map => Route(map, fromX, fromY, toX, toY, keepsPoint: false, nearestFree: false), route => (route.DestinationX, route.DestinationY));

    public static WanderRoute? FindToPoint(PathInfo mover, int fromX, int fromY, int toX, int toY) =>
        (mover ?? throw new ArgumentNullException(nameof(mover))).Move(fromX, fromY, toX, toY, map => Route(map, fromX, fromY, toX, toY, keepsPoint: true, nearestFree: false), route => (route.DestinationX, route.DestinationY));

    public static WanderRoute? FindToApproachPoint(PathInfo mover, int fromX, int fromY, int toX, int toY) =>
        (mover ?? throw new ArgumentNullException(nameof(mover))).Move(fromX, fromY, toX, toY, map => Route(map, fromX, fromY, toX, toY, keepsPoint: true, nearestFree: true), route => (route.DestinationX, route.DestinationY));

    public static IReadOnlyList<(int X, int Y)>? FindWaypoints(PathInfo mover, int fromX, int fromY, int toX, int toY) =>
        (mover ?? throw new ArgumentNullException(nameof(mover))).Move(fromX, fromY, toX, toY, map => Waypoints(map, fromX, fromY, toX, toY), points => points[^1]);

    private static List<(int X, int Y)>? Waypoints(PathCells map, int fromX, int fromY, int toX, int toY) =>
        Plan(map, fromX, fromY, toX, toY, keepsPoint: false, nearestFree: false) is { } plan ? Waypoints(plan) : null;

    public const int LineSampleStep = 4;

    public static IReadOnlyList<RouteLeg> Legs(ZoneGeometry geometry, int fromX, int fromY, IReadOnlyList<(int X, int Y)> points) =>
        Legs(PathCells.Of(geometry), fromX, fromY, points);

    public static IReadOnlyList<RouteLeg> Legs(PathInfo mover, int fromX, int fromY, IReadOnlyList<(int X, int Y)> points) =>
        Legs(PathCells.Of(mover), fromX, fromY, points);

    private static List<RouteLeg> Legs(PathCells map, int fromX, int fromY, IReadOnlyList<(int X, int Y)> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        var legs = new List<RouteLeg>();
        if (points.Count == 0) return legs;

        var travelled = new double[points.Count];
        double previousX = fromX;
        double previousY = fromY;
        var total = 0.0;
        for (var i = 0; i < points.Count; i++)
        {
            total += Distance(previousX, previousY, points[i].X, points[i].Y);
            travelled[i] = total;
            previousX = points[i].X;
            previousY = points[i].Y;
        }

        var anchorX = fromX;
        var anchorY = fromY;
        var anchorIndex = -1;
        while (anchorIndex < points.Count - 1)
        {
            var reach = anchorIndex + 1;
            for (var candidate = points.Count - 1; candidate > anchorIndex + 1; candidate--)
            {
                if (!IsClearLine(map, anchorX, anchorY, points[candidate].X, points[candidate].Y)) continue;
                reach = candidate;
                break;
            }
            var startDistance = anchorIndex < 0 ? 0.0 : travelled[anchorIndex];
            legs.Add(new RouteLeg(anchorX, anchorY, points[reach].X, points[reach].Y, startDistance, travelled[reach]));
            anchorX = points[reach].X;
            anchorY = points[reach].Y;
            anchorIndex = reach;
        }
        return legs;
    }

    public static bool IsClearLine(ZoneGeometry geometry, int fromX, int fromY, int toX, int toY) =>
        IsClearLine(PathCells.Of(geometry), fromX, fromY, toX, toY);

    private static bool IsClearLine(PathCells map, int fromX, int fromY, int toX, int toY)
    {
        var length = Distance(fromX, fromY, toX, toY);
        var samples = Math.Max(1, (int)Math.Ceiling(length / LineSampleStep));
        var lastCellX = ZoneGeometry.CellOf(fromX);
        var lastCellY = ZoneGeometry.CellOf(fromY);
        for (var i = 1; i <= samples; i++)
        {
            var x = (int)Math.Round(fromX + (toX - fromX) * (double)i / samples);
            var y = (int)Math.Round(fromY + (toY - fromY) * (double)i / samples);
            var cellX = ZoneGeometry.CellOf(x);
            var cellY = ZoneGeometry.CellOf(y);
            if (cellX == lastCellX && cellY == lastCellY) continue;
            if (!map.ContainsCell(cellX, cellY) || map.IsWallAt(cellX, cellY)) return false;
            if (cellX != lastCellX && cellY != lastCellY
                && (map.IsWallAt(cellX, lastCellY) || map.IsWallAt(lastCellX, cellY)))
            {
                return false;
            }
            lastCellX = cellX;
            lastCellY = cellY;
        }
        return true;
    }

    private static List<(int X, int Y)> Waypoints(RoutePlan plan)
    {
        var points = new List<(int X, int Y)>(plan.Cells.Count);
        for (var i = 1; i < plan.Cells.Count - 1; i++)
        {
            points.Add((ZoneGeometry.CentreOf(plan.Cells[i].X), ZoneGeometry.CentreOf(plan.Cells[i].Y)));
        }
        points.Add((plan.DestinationX, plan.DestinationY));
        return points;
    }

    private static WanderRoute? Route(PathCells map, int fromX, int fromY, int toX, int toY, bool keepsPoint, bool nearestFree)
    {
        if (Plan(map, fromX, fromY, toX, toY, keepsPoint, nearestFree) is not { } plan) return null;

        var length = 0.0;
        var points = new List<(int X, int Y)>(plan.Cells.Count);
        double previousX = fromX;
        double previousY = fromY;
        for (var i = 1; i < plan.Cells.Count; i++)
        {
            var centreX = ZoneGeometry.CentreOf(plan.Cells[i].X);
            var centreY = ZoneGeometry.CentreOf(plan.Cells[i].Y);
            length += Distance(previousX, previousY, centreX, centreY);
            points.Add((centreX, centreY));
            previousX = centreX;
            previousY = centreY;
        }

        length += Distance(previousX, previousY, plan.DestinationX, plan.DestinationY);
        points.Add((plan.DestinationX, plan.DestinationY));
        return new WanderRoute(plan.DestinationX, plan.DestinationY, length, points);
    }

    private sealed record RoutePlan(List<(int X, int Y)> Cells, int DestinationX, int DestinationY);

    private static RoutePlan? Plan(PathCells map, int fromX, int fromY, int toX, int toY, bool keepsPoint, bool nearestFree)
    {
        ArgumentNullException.ThrowIfNull(map);
        if (PlanDirect(map, fromX, fromY, toX, toY, keepsPoint, nearestFree) is { } direct) return direct;
        var startX = ZoneGeometry.CellOf(fromX);
        var startY = ZoneGeometry.CellOf(fromY);
        if (!map.ContainsCell(startX, startY) || (startX == ZoneGeometry.CellOf(toX) && startY == ZoneGeometry.CellOf(toY))) return null;
        return map.IsStartReserved(startX, startY) ? PlanFromBlockedStart(map, startX, startY, toX, toY, keepsPoint, nearestFree) : null;
    }

    private static RoutePlan? PlanDirect(PathCells map, int fromX, int fromY, int toX, int toY, bool keepsPoint, bool nearestFree)
    {

        var startX = ZoneGeometry.CellOf(fromX);
        var startY = ZoneGeometry.CellOf(fromY);
        var goalX = ZoneGeometry.CellOf(toX);
        var goalY = ZoneGeometry.CellOf(toY);
        var goalCellX = goalX;
        var goalCellY = goalY;

        if (!map.ContainsCell(startX, startY)) return null;
        if (!map.ContainsCell(goalX, goalY)) return null;
        if (map.IsStartBlocked(startX, startY)) return PlanFromBlockedStart(map, startX, startY, toX, toY, keepsPoint, nearestFree);
        var goalIsFree = map.IsFreeDestination(goalX, goalY);
        if (startX == goalX && startY == goalY)
        {
            return keepsPoint && goalIsFree && (fromX != toX || fromY != toY)
                ? new RoutePlan([(startX, startY)], toX, toY)
                : null;
        }
        List<(int X, int Y)>? cells = null;
        var goalReachable = goalIsFree;
        if (goalIsFree)
        {
            cells = Search(map, startX, startY, goalX, goalY);
        }
        else
        {
            var blockedX = goalX;
            var blockedY = goalY;
            goalReachable = TryReplaceDestination(map, ref goalX, ref goalY);
            if (goalReachable)
            {
                cells = Search(map, startX, startY, goalX, goalY);
            }
            if (cells is null && nearestFree)
            {
                foreach (var (candidateX, candidateY) in NearestFreeCells(map, startX, startY, blockedX, blockedY))
                {
                    if (candidateX == startX && candidateY == startY) return null;
                    cells = Search(map, startX, startY, candidateX, candidateY);
                    if (cells is null) continue;
                    goalX = candidateX;
                    goalY = candidateY;
                    break;
                }
            }
        }
        if (cells is not null && cells.Count - 1 > MaxWaypoints) return null;
        if (cells is null)
        {
            if (StupidWalk(map, fromX, fromY, toX, toY) is not { Points.Count: > 0 } walk) return null;
            var walked = new List<(int X, int Y)>(walk.Points.Count + 1) { (startX, startY) };
            foreach (var point in walk.Points) walked.Add((ZoneGeometry.CellOf(point.X), ZoneGeometry.CellOf(point.Y)));
            var last = walked[^1];
            var reachedGoal = last.X == goalCellX && last.Y == goalCellY;
            return new RoutePlan(
                walked,
                reachedGoal && keepsPoint && goalIsFree ? toX : walk.EndX,
                reachedGoal && keepsPoint && goalIsFree ? toY : walk.EndY);
        }
        var destinationX = keepsPoint && goalIsFree ? toX : ZoneGeometry.CentreOf(goalX);
        var destinationY = keepsPoint && goalIsFree ? toY : ZoneGeometry.CentreOf(goalY);
        return new RoutePlan(cells, destinationX, destinationY);
    }

    private static RoutePlan? PlanFromBlockedStart(PathCells map, int startX, int startY, int toX, int toY, bool keepsPoint, bool nearestFree)
    {
        if (NearestFreeCell(map, startX, startY) is not { } exit) return null;
        var escape = StraightCells(startX, startY, exit.X, exit.Y);
        var exitCentreX = ZoneGeometry.CentreOf(exit.X);
        var exitCentreY = ZoneGeometry.CentreOf(exit.Y);
        if (exit.X == ZoneGeometry.CellOf(toX) && exit.Y == ZoneGeometry.CellOf(toY))
        {
            return new RoutePlan(escape, exitCentreX, exitCentreY);
        }
        if (Plan(map, exitCentreX, exitCentreY, toX, toY, keepsPoint, nearestFree) is not { } onward) return null;
        var cells = new List<(int X, int Y)>(escape);
        cells.AddRange(onward.Cells.Skip(1));
        return cells.Count - 1 > MaxWaypoints ? null : new RoutePlan(cells, onward.DestinationX, onward.DestinationY);
    }

    private static (int X, int Y)? NearestFreeCell(PathCells map, int cellX, int cellY)
    {
        for (var radius = 1; radius <= BlockedStartRadius; radius++)
        {
            (int X, int Y)? best = null;
            long bestDistance = long.MaxValue;
            for (var offsetY = -radius; offsetY <= radius; offsetY++)
            {
                for (var offsetX = -radius; offsetX <= radius; offsetX++)
                {
                    if (Math.Max(Math.Abs(offsetX), Math.Abs(offsetY)) != radius) continue;
                    var candidateX = cellX + offsetX;
                    var candidateY = cellY + offsetY;
                    if (!map.ContainsCell(candidateX, candidateY) || !map.IsFreeDestination(candidateX, candidateY)) continue;
                    var distance = SquaredCellDistance((candidateX, candidateY), cellX, cellY);
                    if (distance >= bestDistance) continue;
                    best = (candidateX, candidateY);
                    bestDistance = distance;
                }
            }
            if (best is not null) return best;
        }
        return null;
    }

    private static List<(int X, int Y)> StraightCells(int fromX, int fromY, int toX, int toY)
    {
        var steps = Math.Max(Math.Abs(toX - fromX), Math.Abs(toY - fromY));
        var cells = new List<(int X, int Y)>(steps + 1) { (fromX, fromY) };
        for (var step = 1; step <= steps; step++)
        {
            cells.Add((fromX + (int)Math.Round((double)(toX - fromX) * step / steps), fromY + (int)Math.Round((double)(toY - fromY) * step / steps)));
        }
        return cells;
    }

    private static bool Closed(PathCells map, int cellX, int cellY) =>
        !map.ContainsCell(cellX, cellY) || map.IsBlocked(cellX, cellY);

    public static (int X, int Y) StraightWalkEnd(ZoneGeometry geometry, int fromX, int fromY, int toX, int toY)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        if (StupidWalk(PathCells.Of(geometry), fromX, fromY, toX, toY) is not { Points.Count: > 0 } walk) return (fromX, fromY);
        var last = walk.Points[^1];
        return ZoneGeometry.CellOf(last.X) == ZoneGeometry.CellOf(toX) && ZoneGeometry.CellOf(last.Y) == ZoneGeometry.CellOf(toY)
            ? (toX, toY)
            : (walk.EndX, walk.EndY);
    }

    public const int PathCapacity = 128;

    public sealed record StupidWalkResult(IReadOnlyList<(int X, int Y)> Points, int EndX, int EndY);

    public static StupidWalkResult? StupidWalk(ZoneGeometry geometry, int fromX, int fromY, int toX, int toY) =>
        StupidWalk(PathCells.Of(geometry), fromX, fromY, toX, toY);

    private static StupidWalkResult? StupidWalk(PathCells map, int fromX, int fromY, int toX, int toY)
    {
        ArgumentNullException.ThrowIfNull(map);
        var start = (X: ZoneGeometry.CellOf(fromX), Y: ZoneGeometry.CellOf(fromY));
        var goal = (X: ZoneGeometry.CellOf(toX), Y: ZoneGeometry.CellOf(toY));
        if (start == goal || !map.ContainsCell(goal.X, goal.Y)) return null;

        var path = new List<(int X, int Y)> { (fromX, fromY) };
        var current = start;
        var previous = start;
        var trail = start;
        var steps = 1;
        while (current != goal)
        {
            var deltaX = goal.X - current.X;
            var deltaY = goal.Y - current.Y;
            var signX = Math.Sign(deltaX);
            var signY = Math.Sign(deltaY);
            current = (current.X + signX, current.Y + signY);
            if (Closed(map, current.X, current.Y))
            {
                current = deltaX == 0 ? (current.X - 1, current.Y)
                    : deltaY == 0 ? (current.X, current.Y - 1)
                    : (current.X - signX, current.Y);
                if (Closed(map, current.X, current.Y))
                {
                    current = deltaX == 0 ? (current.X + 2, current.Y)
                        : deltaY == 0 ? (current.X, current.Y + 2)
                        : (current.X + signX, current.Y - signY);
                    if (Closed(map, current.X, current.Y))
                    {
                        if (steps < 2) return null;
                        break;
                    }
                }
            }
            if (previous == current) break;
            previous = trail;
            trail = current;
            if (path.Count < PathCapacity) path.Add((ZoneGeometry.CentreOf(current.X), ZoneGeometry.CentreOf(current.Y)));
            steps++;
        }

        while (true)
        {
            var front = path[^1];
            var frontCell = (X: ZoneGeometry.CellOf(front.X), Y: ZoneGeometry.CellOf(front.Y));
            if (map.ContainsCell(frontCell.X, frontCell.Y) && map.IsFreeDestination(frontCell.X, frontCell.Y))
            {
                return Walked(path, ZoneGeometry.CentreOf(frontCell.X), ZoneGeometry.CentreOf(frontCell.Y));
            }

            path.RemoveAt(path.Count - 1);
            if (path.Count == 0) return null;
            var next = path[^1];
            var shiftX = frontCell.X - ZoneGeometry.CellOf(next.X);
            var shiftY = frontCell.Y - ZoneGeometry.CellOf(next.Y);
            var first = shiftX == 0 ? (frontCell.X + 1, frontCell.Y) : shiftY == 0 ? (frontCell.X, frontCell.Y + 1) : (frontCell.X + shiftX, frontCell.Y);
            var second = shiftX == 0 ? (frontCell.X - 1, frontCell.Y) : shiftY == 0 ? (frontCell.X, frontCell.Y - 1) : (frontCell.X, frontCell.Y + shiftY);
            foreach (var candidate in new[] { first, second })
            {
                if (!map.ContainsCell(candidate.Item1, candidate.Item2) || !map.IsFreeDestination(candidate.Item1, candidate.Item2)) continue;
                var endX = ZoneGeometry.CentreOf(candidate.Item1);
                var endY = ZoneGeometry.CentreOf(candidate.Item2);
                if (path.Count < PathCapacity) path.Add((endX, endY));
                return Walked(path, endX, endY);
            }
        }
    }

    private static StupidWalkResult Walked(List<(int X, int Y)> path, int endX, int endY) =>
        new(path.Skip(1).ToList(), endX, endY);

    private static bool TryReplaceDestination(PathCells map, ref int cellX, ref int cellY)
    {
        var column = cellX + ReplacementColumnOffset;
        foreach (var rowOffset in ReplacementRowOffsets)
        {
            var row = cellY + rowOffset;
            if (!map.ContainsCell(column, row)) continue;
            if (!map.IsFreeDestination(column, row)) continue;
            cellX = column;
            cellY = row;
            return true;
        }
        return false;
    }

    private static IEnumerable<(int X, int Y)> NearestFreeCells(PathCells map, int startX, int startY, int blockedX, int blockedY)
    {
        for (var radius = 1; radius <= FreeDestinationRadius; radius++)
        {
            var ring = new List<(int X, int Y)>();
            for (var offsetY = -radius; offsetY <= radius; offsetY++)
            {
                for (var offsetX = -radius; offsetX <= radius; offsetX++)
                {
                    if (Math.Max(Math.Abs(offsetX), Math.Abs(offsetY)) != radius) continue;
                    var cellX = blockedX + offsetX;
                    var cellY = blockedY + offsetY;
                    if (map.ContainsCell(cellX, cellY) && map.IsFreeDestination(cellX, cellY)) ring.Add((cellX, cellY));
                }
            }
            if (ring.Count == 0) continue;
            ring.Sort((a, b) => SquaredCellDistance(a, startX, startY).CompareTo(SquaredCellDistance(b, startX, startY)));
            foreach (var cell in ring.Take(FreeDestinationCandidates)) yield return cell;
        }
    }

    private static long SquaredCellDistance((int X, int Y) cell, int fromX, int fromY)
    {
        long dx = cell.X - fromX;
        long dy = cell.Y - fromY;
        return dx * dx + dy * dy;
    }

    public const int NodePoolSize = 256;
    private const int PlainCellCost = 2;
    private const int ReservedCellCost = 3;
    private const int TurnCost = 1;
    private const int UnsetNeighbourCell = 0;

    private sealed class SearchNode
    {
        public int Cell;
        public int X;
        public int Y;
        public SearchNode? Parent;
        public int G;
        public int H;
        public int F;
        public bool Closed;
        public readonly List<SearchNode> Children = new(8);
    }

    private static List<(int X, int Y)>? Search(PathCells map, int startX, int startY, int goalX, int goalY)
    {
        var width = map.CellsX;
        var goal = goalY * width + goalX;
        var nodes = new Dictionary<int, SearchNode>();
        var open = new List<SearchNode>();

        var start = new SearchNode
        {
            Cell = startY * width + startX,
            X = startX,
            Y = startY,
            H = Heuristic(startX, startY, goalX, goalY),
        };
        start.F = start.H;
        nodes[start.Cell] = start;
        open.Add(start);

        while (open.Count > 0)
        {
            var current = open[0];
            open.RemoveAt(0);
            current.Closed = true;
            if (current.Cell == goal) return Rebuild(current, width);

            for (var stepX = -1; stepX <= 1; stepX++)
            {
                for (var stepY = -1; stepY <= 1; stepY++)
                {
                    if (stepX == 0 && stepY == 0) continue;
                    var nextX = current.X + stepX;
                    var nextY = current.Y + stepY;
                    if (!map.ContainsCell(nextX, nextY) || map.IsBlocked(nextX, nextY)) continue;
                    if (nodes.Count >= NodePoolSize) return null;
                    Relax(map, nodes, open, current, nextX, nextY, goalX, goalY);
                }
            }
        }
        return null;
    }

    private static void Relax(
        PathCells map,
        Dictionary<int, SearchNode> nodes,
        List<SearchNode> open,
        SearchNode current,
        int nextX,
        int nextY,
        int goalX,
        int goalY)
    {
        var cell = nextY * map.CellsX + nextX;
        var g = StepCost(map, current, UnsetNeighbourCell) + current.G;
        if (nodes.TryGetValue(cell, out var known))
        {
            current.Children.Add(known);
            if (g >= known.G) return;
            known.Parent = current;
            known.G = g;
            known.F = g + known.H;
            if (known.Closed) Propagate(map, known);
            return;
        }

        var created = new SearchNode
        {
            Cell = cell,
            X = nextX,
            Y = nextY,
            Parent = current,
            G = g,
            H = Heuristic(nextX, nextY, goalX, goalY),
        };
        created.F = created.G + created.H;
        nodes[cell] = created;
        var at = 0;
        while (at < open.Count && created.F > open[at].F) at++;
        open.Insert(at, created);
        current.Children.Add(created);
    }

    private static int StepCost(PathCells map, SearchNode from, int toCell)
    {
        var cost = map.IsOpenGround(toCell % map.CellsX, toCell / map.CellsX) ? PlainCellCost : ReservedCellCost;
        if (from.Parent is { } before && before.Cell - from.Cell != from.Cell - toCell) cost += TurnCost;
        return cost;
    }

    private static void Propagate(PathCells map, SearchNode changed)
    {
        foreach (var child in changed.Children)
        {
            if (changed.G + 1 >= child.G) continue;
            child.G = changed.G + 1;
            child.F = child.G + child.H;
            child.Parent = changed;
        }
        var pending = new Stack<SearchNode>();
        foreach (var child in changed.Children)
        {
            if (child.Parent == changed) pending.Push(child);
        }
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            foreach (var child in node.Children)
            {
                if (node.G + 1 >= child.G) continue;
                child.G = StepCost(map, node, child.Cell) + node.G;
                child.F = child.G + child.H;
                child.Parent = node;
                pending.Push(child);
            }
        }
    }

    private static int Heuristic(int cellX, int cellY, int goalX, int goalY)
        => (Math.Abs(cellX - goalX) + Math.Abs(cellY - goalY)) * HeuristicWeight;

    private static List<(int X, int Y)> Rebuild(SearchNode goal, int width)
    {
        var cells = new List<(int X, int Y)>();
        for (var node = goal; node is not null; node = node.Parent) cells.Add((node.Cell % width, node.Cell / width));
        cells.Reverse();
        return cells;
    }

    private static double Distance(double x1, double y1, double x2, double y2)
    {
        var dx = x2 - x1;
        var dy = y2 - y1;
        return Math.Sqrt(dx * dx + dy * dy);
    }
}
