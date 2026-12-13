namespace tPoseidon.Core.ClientArt.Studio;

public enum DrawingTool
{
    Pen,
    Eraser,
    Line,
    Fill,
    Lighter,
    Darker,
    Pick,
    Select,
}

public readonly record struct DrawingArea(int X, int Y, int Width, int Height)
{
    public bool Holds(int x, int y) => x >= X && y >= Y && x < X + Width && y < Y + Height;
}

public sealed class DrawingBoard
{
    public const int MaxSize = 6;
    public const int MaxSteps = 200;

    private readonly IReadOnlyList<NriAnimation> _animations;
    private readonly ClientPicture[] _pictures;
    private readonly List<Change[]> _done = [];
    private readonly List<Change[]> _undone = [];
    private Stroke? _stroke;
    private Lifted? _lifted;
    private ClientPicture? _clip;
    private DrawingArea _clipArea;
    private DrawingTool _tool;

    public DrawingBoard(FashionArt art, ColorSets? sets = null)
    {
        ArgumentNullException.ThrowIfNull(art);
        _pictures = [.. art.Pictures];
        _animations = art.Animations;
        Sets = sets ?? ColorSets.Empty;
    }

    public event Action? Changed;

    public event Action? Edited;

    public ColorSets Sets { get; private set; }

    public ColorSet? ChosenSet { get; private set; }

    public Rgb Color { get; private set; } = new(90, 120, 200);

    public int Size { get; private set; } = 1;

    public bool Mirror { get; private set; }

    public int View { get; private set; }

    public DrawingArea? Selection { get; private set; }

    public bool Drawing => _stroke is not null;

    public bool CanUndo => _done.Count > 0;

    public bool CanRedo => _undone.Count > 0;

    public bool CanPaste => _clip is not null;

    public bool IsBlank => Array.TrueForAll(_pictures, picture => picture.IsBlank);

    public IReadOnlyList<ClientPicture> Pictures => _pictures;

    public ClientPicture Picture => _pictures[View];

    public DrawingTool Tool => _tool;

    public FashionArt Art() => ArtRoom.Trim(new FashionArt([.. _pictures], _animations));

    public void Use(ColorSets sets)
    {
        Sets = sets ?? throw new ArgumentNullException(nameof(sets));
        Changed?.Invoke();
    }

    public void ChooseTool(DrawingTool tool)
    {
        if (_tool == tool) return;
        Release();
        _tool = tool;
        Drop();
        Changed?.Invoke();
    }

    public void Choose(int view)
    {
        if (view < 0 || view >= _pictures.Length || view == View) return;
        Release();
        Drop();
        View = view;
        Changed?.Invoke();
    }

    public void ChooseColor(Rgb color, ColorSet? set = null)
    {
        Color = color;
        ChosenSet = set;
        if (_tool is not (DrawingTool.Pen or DrawingTool.Line or DrawingTool.Fill)) ChooseTool(DrawingTool.Pen);
        Changed?.Invoke();
    }

    public void ChooseSize(int size)
    {
        Size = Math.Clamp(size, 1, MaxSize);
        Changed?.Invoke();
    }

    public void ChooseMirror(bool mirror)
    {
        Mirror = mirror;
        Changed?.Invoke();
    }

    public Rgb? ColorAt(int x, int y) => ColorOf(Picture, x, y);

    public void Press(int x, int y, DrawingTool? with = null)
    {
        Release();
        var tool = with ?? _tool;
        if (tool == DrawingTool.Pick)
        {
            if (ColorAt(x, y) is { } color) ChooseColor(color, Sets.All.FirstOrDefault(set => set.Tones.Contains(color)));
            return;
        }

        if (tool == DrawingTool.Fill)
        {
            Fill(x, y);
            return;
        }

        var held = tool == DrawingTool.Select && Selection is { } area && area.Holds(x, y) ? Selection : null;
        _stroke = new Stroke(tool, x, y, Picture.Rgba, new bool[Picture.Width * Picture.Height], held is { } grip ? (x - grip.X, y - grip.Y) : null);
        if (held is { } lifted) Lift(lifted);
        else if (tool == DrawingTool.Select) Drop();
        else Extend(_stroke, x, y);
        Changed?.Invoke();
    }

    public void Drag(int x, int y)
    {
        if (_stroke is not { } stroke || (stroke.X == x && stroke.Y == y)) return;
        if (stroke.Tool != DrawingTool.Select) Extend(stroke, x, y);
        else if (stroke.Grip is { } grip) Put(x - grip.X, y - grip.Y);
        else Selection = Inside(new DrawingArea(Math.Min(stroke.FirstX, x), Math.Min(stroke.FirstY, y), Math.Abs(x - stroke.FirstX) + 1, Math.Abs(y - stroke.FirstY) + 1));
        (stroke.X, stroke.Y) = (x, y);
        Changed?.Invoke();
    }

    public void Release()
    {
        if (_stroke is not { } stroke) return;
        _stroke = null;
        Keep([new Change(View, stroke.Before, Picture.Rgba)]);
        Changed?.Invoke();
    }

    public void Undo() => Step(_done, _undone, change => change.Before);

    public void Redo() => Step(_undone, _done, change => change.After);

    public void SelectAll()
    {
        ChooseTool(DrawingTool.Select);
        Release();
        Drop();
        Selection = new DrawingArea(0, 0, Picture.Width, Picture.Height);
        Changed?.Invoke();
    }

    public void Copy()
    {
        Release();
        _clipArea = Selection ?? new DrawingArea(0, 0, Picture.Width, Picture.Height);
        _clip = _lifted?.Picture ?? Part(Picture, _clipArea);
        Changed?.Invoke();
    }

    public void Paste()
    {
        if (_clip is not { } clip) return;
        Release();
        _tool = DrawingTool.Select;
        Drop();
        var before = Picture.Rgba;
        _lifted = new Lifted(clip, before);
        Put(Math.Clamp(_clipArea.X, 1 - clip.Width, Picture.Width - 1), Math.Clamp(_clipArea.Y, 1 - clip.Height, Picture.Height - 1));
        Keep([new Change(View, before, Picture.Rgba)]);
        Changed?.Invoke();
    }

    public void Nudge(int x, int y, bool everyView = false)
    {
        Release();
        if (!everyView && Selection is { } area)
        {
            var before = Picture.Rgba;
            Lift(area);
            Put(area.X + x, area.Y + y);
            Keep([new Change(View, before, Picture.Rgba)]);
        }
        else
        {
            Drop();
            Redraw(everyView, (_, picture) => Over(new byte[picture.Rgba.Length], picture, picture, x, y));
        }

        Changed?.Invoke();
    }

    public void Flip()
    {
        Release();
        Drop();
        Redraw(false, (_, picture) =>
        {
            var pixels = new byte[picture.Rgba.Length];
            for (var y = 0; y < picture.Height; y++)
            {
                for (var x = 0; x < picture.Width; x++) Array.Copy(picture.Rgba, (y * picture.Width + x) * 4, pixels, (y * picture.Width + picture.Width - 1 - x) * 4, 4);
            }

            return pixels;
        });
        Changed?.Invoke();
    }

    public void Clear(bool everyView = false)
    {
        Release();
        var area = everyView ? null : Selection;
        if (area is { } chosen) Lift(chosen);
        var under = _lifted?.Under;
        Drop();
        Redraw(everyView, (_, picture) => area is not null && under is not null ? under : new byte[picture.Rgba.Length]);
        Changed?.Invoke();
    }

    public void Outline()
    {
        Release();
        Drop();
        Redraw(false, (_, picture) =>
        {
            var pixels = (byte[])picture.Rgba.Clone();
            for (var y = 0; y < picture.Height; y++)
            {
                for (var x = 0; x < picture.Width; x++)
                {
                    if (ColorOf(picture, x, y) is null && (ColorOf(picture, x, y + 1) ?? ColorOf(picture, x - 1, y) ?? ColorOf(picture, x + 1, y) ?? ColorOf(picture, x, y - 1)) is { } near) Paint(pixels, picture.Width, x, y, Sets.Outline(near, ChosenSet));
                }
            }

            return pixels;
        });
        Changed?.Invoke();
    }

    public void Add(IReadOnlyList<ClientPicture?> parts, bool behind)
    {
        ArgumentNullException.ThrowIfNull(parts);
        Release();
        Drop();
        Redraw(true, (view, picture) =>
        {
            if (view >= parts.Count || parts[view] is not { } part) return picture.Rgba;
            var (under, over) = behind ? (part, picture) : (picture, part);
            return Over(Over(new byte[picture.Rgba.Length], picture, under, 0, 0), picture, over, 0, 0);
        });
        Changed?.Invoke();
    }

    public void Place(ClientPicture part)
    {
        ArgumentNullException.ThrowIfNull(part);
        if (ArtRoom.Filled(part) is not { } area) return;
        Release();
        _clip = Part(part, area);
        _clipArea = area;
        Paste();
    }

    private static Rgb? ColorOf(ClientPicture picture, int x, int y)
    {
        if (x < 0 || y < 0 || x >= picture.Width || y >= picture.Height) return null;
        var at = (y * picture.Width + x) * 4;
        return picture.Rgba[at + 3] == 0 ? null : new Rgb(picture.Rgba[at], picture.Rgba[at + 1], picture.Rgba[at + 2]);
    }

    private static void Paint(byte[] pixels, int width, int x, int y, Rgb color)
    {
        var at = (y * width + x) * 4;
        (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]) = (color.Red, color.Green, color.Blue, 255);
    }

    private static ClientPicture Part(ClientPicture picture, DrawingArea area)
    {
        var pixels = new byte[area.Width * area.Height * 4];
        for (var y = 0; y < area.Height; y++)
        {
            for (var x = 0; x < area.Width; x++)
            {
                var (column, row) = (area.X + x, area.Y + y);
                if (column < 0 || row < 0 || column >= picture.Width || row >= picture.Height) continue;
                Array.Copy(picture.Rgba, (row * picture.Width + column) * 4, pixels, (y * area.Width + x) * 4, 4);
            }
        }

        return new ClientPicture(area.Width, area.Height, pixels);
    }

    private static byte[] Over(byte[] pixels, ClientPicture size, ClientPicture part, int left, int top)
    {
        for (var y = 0; y < part.Height; y++)
        {
            for (var x = 0; x < part.Width; x++)
            {
                var (column, row) = (left + x, top + y);
                var source = (y * part.Width + x) * 4;
                if (column < 0 || row < 0 || column >= size.Width || row >= size.Height || part.Rgba[source + 3] == 0) continue;
                var target = (row * size.Width + column) * 4;
                if (pixels[target + 3] == 0) Array.Copy(part.Rgba, source, pixels, target, 4);
                else NriFile.BlendPixel(pixels, target, part.Rgba, source, part.Rgba[source + 3]);
            }
        }

        return pixels;
    }

    private DrawingArea? Inside(DrawingArea area)
    {
        var (left, top) = (Math.Max(0, area.X), Math.Max(0, area.Y));
        var (right, bottom) = (Math.Min(Picture.Width, area.X + area.Width), Math.Min(Picture.Height, area.Y + area.Height));
        return right <= left || bottom <= top ? null : new DrawingArea(left, top, right - left, bottom - top);
    }

    private void Drop()
    {
        _lifted = null;
        Selection = null;
    }

    private void Lift(DrawingArea area)
    {
        if (_lifted is not null) return;
        var under = (byte[])Picture.Rgba.Clone();
        for (var y = Math.Max(0, area.Y); y < Math.Min(Picture.Height, area.Y + area.Height); y++)
        {
            for (var x = Math.Max(0, area.X); x < Math.Min(Picture.Width, area.X + area.Width); x++) Array.Clear(under, (y * Picture.Width + x) * 4, 4);
        }

        _lifted = new Lifted(Part(Picture, area), under);
    }

    private void Put(int x, int y)
    {
        if (_lifted is not { } lifted) return;
        _pictures[View] = new ClientPicture(Picture.Width, Picture.Height, Over((byte[])lifted.Under.Clone(), Picture, lifted.Picture, x, y));
        Selection = new DrawingArea(x, y, lifted.Picture.Width, lifted.Picture.Height);
    }

    private void Extend(Stroke stroke, int x, int y)
    {
        var picture = Picture;
        var straight = stroke.Tool == DrawingTool.Line;
        var pixels = (byte[])(straight ? stroke.Before : picture.Rgba).Clone();
        var (fromX, fromY) = straight ? (stroke.FirstX, stroke.FirstY) : (stroke.X, stroke.Y);
        var steps = Math.Max(Math.Abs(x - fromX), Math.Abs(y - fromY));
        for (var step = 0; step <= steps; step++)
        {
            var along = steps == 0 ? 0 : (double)step / steps;
            Dot(stroke, pixels, picture, fromX + (int)Math.Round((x - fromX) * along, MidpointRounding.AwayFromZero), fromY + (int)Math.Round((y - fromY) * along, MidpointRounding.AwayFromZero));
        }

        _pictures[View] = new ClientPicture(picture.Width, picture.Height, pixels);
    }

    private void Dot(Stroke stroke, byte[] pixels, ClientPicture picture, int x, int y)
    {
        var back = (Size - 1) / 2;
        for (var row = 0; row < Size; row++)
        {
            for (var column = 0; column < Size; column++)
            {
                if (Size > 2 && (row == 0 || row == Size - 1) && (column == 0 || column == Size - 1)) continue;
                var (across, down) = (x - back + column, y - back + row);
                Ink(stroke, pixels, picture, across, down);
                if (Mirror) Ink(stroke, pixels, picture, picture.Width - 1 - across, down);
            }
        }
    }

    private void Ink(Stroke stroke, byte[] pixels, ClientPicture picture, int x, int y)
    {
        if (x < 0 || y < 0 || x >= picture.Width || y >= picture.Height) return;
        var place = y * picture.Width + x;
        var at = place * 4;
        if (stroke.Tool == DrawingTool.Eraser)
        {
            Array.Clear(pixels, at, 4);
        }
        else if (stroke.Tool is DrawingTool.Lighter or DrawingTool.Darker)
        {
            if (pixels[at + 3] == 0 || stroke.Touched[place]) return;
            stroke.Touched[place] = true;
            var shifted = Sets.Shift(new Rgb(pixels[at], pixels[at + 1], pixels[at + 2]), stroke.Tool == DrawingTool.Lighter ? 1 : -1, ChosenSet);
            (pixels[at], pixels[at + 1], pixels[at + 2]) = (shifted.Red, shifted.Green, shifted.Blue);
        }
        else
        {
            Paint(pixels, picture.Width, x, y, Color);
        }
    }

    private void Fill(int x, int y)
    {
        var picture = Picture;
        if (x < 0 || y < 0 || x >= picture.Width || y >= picture.Height) return;
        var start = ColorAt(x, y);
        var open = false;
        var seen = new bool[picture.Width * picture.Height];
        var waiting = new Stack<(int X, int Y)>();
        var region = new List<(int X, int Y)>();
        waiting.Push((x, y));
        seen[y * picture.Width + x] = true;
        while (waiting.TryPop(out var place))
        {
            region.Add(place);
            foreach (var (nextX, nextY) in new[] { (place.X - 1, place.Y), (place.X + 1, place.Y), (place.X, place.Y - 1), (place.X, place.Y + 1) })
            {
                if (nextX < 0 || nextY < 0 || nextX >= picture.Width || nextY >= picture.Height)
                {
                    open = true;
                    continue;
                }

                if (seen[nextY * picture.Width + nextX] || ColorAt(nextX, nextY) != start) continue;
                seen[nextY * picture.Width + nextX] = true;
                waiting.Push((nextX, nextY));
            }
        }

        if (open && start is null) return;
        var pixels = (byte[])picture.Rgba.Clone();
        foreach (var (column, row) in region) Paint(pixels, picture.Width, column, row, Color);
        _pictures[View] = new ClientPicture(picture.Width, picture.Height, pixels);
        Keep([new Change(View, picture.Rgba, pixels)]);
        Changed?.Invoke();
    }

    private void Redraw(bool everyView, Func<int, ClientPicture, byte[]> draw)
    {
        var changes = new List<Change>();
        for (var view = 0; view < _pictures.Length; view++)
        {
            if (!everyView && view != View) continue;
            var picture = _pictures[view];
            var pixels = draw(view, picture);
            changes.Add(new Change(view, picture.Rgba, pixels));
            _pictures[view] = new ClientPicture(picture.Width, picture.Height, pixels);
        }

        Keep([.. changes]);
    }

    private void Keep(Change[] changes)
    {
        var real = changes.Where(change => !change.Before.AsSpan().SequenceEqual(change.After)).ToArray();
        if (real.Length == 0) return;
        _done.Add(real);
        if (_done.Count > MaxSteps) _done.RemoveAt(0);
        _undone.Clear();
        Edited?.Invoke();
    }

    private void Step(List<Change[]> from, List<Change[]> to, Func<Change, byte[]> pixels)
    {
        Release();
        if (from.Count == 0) return;
        Drop();
        var changes = from[^1];
        from.RemoveAt(from.Count - 1);
        to.Add(changes);
        foreach (var change in changes) _pictures[change.View] = new ClientPicture(_pictures[change.View].Width, _pictures[change.View].Height, pixels(change));
        if (Array.TrueForAll(changes, change => change.View != View)) View = changes[0].View;
        Edited?.Invoke();
        Changed?.Invoke();
    }

    private sealed record Change(int View, byte[] Before, byte[] After);

    private sealed record Lifted(ClientPicture Picture, byte[] Under);

    private sealed class Stroke(DrawingTool tool, int x, int y, byte[] before, bool[] touched, (int X, int Y)? grip)
    {
        public DrawingTool Tool { get; } = tool;

        public int FirstX { get; } = x;

        public int FirstY { get; } = y;

        public int X { get; set; } = x;

        public int Y { get; set; } = y;

        public byte[] Before { get; } = before;

        public bool[] Touched { get; } = touched;

        public (int X, int Y)? Grip { get; } = grip;
    }
}
