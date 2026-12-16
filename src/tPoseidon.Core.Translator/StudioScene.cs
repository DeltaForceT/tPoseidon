namespace tPoseidon.Core.Translator;

public sealed record ScenePart(string Table, string Key, string Korean);

public sealed record SceneText(string Table, string Key, string Korean, TextPlace Place, int X, int Y, int Width, int Height, string Ucf, string? XKey, string? YKey, string? WidthKey, string? WidthSite = null, IReadOnlyList<ScenePart>? Parts = null, string Format = "{0}")
{
    public bool Movable => Place == TextPlace.Box && XKey is not null && YKey is not null;

    public bool Resizable => Place != TextPlace.Title && (WidthKey is not null || WidthSite is not null);

    public string File => WidthKey is null && WidthSite is not null ? ClientCode.File : Ucf;

    public IReadOnlyList<ScenePart> All => Parts ?? [new ScenePart(Table, Key, Korean)];
}

public sealed record SceneArt(string Nri, string Animation, int X, int Y, int? Span = null);

public sealed record WindowScene(StudioWindow Window, int Width, int Height, IReadOnlyList<SceneArt> Art, IReadOnlyList<SceneText> Texts);

public static class StudioScene
{
    public const int DefaultTextHeight = 16;

    private static readonly IReadOnlyDictionary<string, int> NoValues = new Dictionary<string, int>();

    public static WindowScene? Resolve(StudioWindow window, UiBoxes boxes, StudioCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(boxes);
        ArgumentNullException.ThrowIfNull(catalog);
        IReadOnlyDictionary<string, int> values = window.Ucf.Length == 0 ? NoValues : boxes.Read(window.Ucf) ?? NoValues;
        if (window.Ucf.Length > 0 && values.Count == 0 || LayoutExpr.Eval(window.Width, values) is not { } width || LayoutExpr.Eval(window.Height, values) is not { } height || width <= 0 || height <= 0)
        {
            return null;
        }

        var art = new List<SceneArt>();
        foreach (var item in window.Art)
        {
            if (LayoutExpr.Eval(item.X, values) is { } x && LayoutExpr.Eval(item.Y, values) is { } y)
            {
                art.Add(new SceneArt(item.Nri, item.Animation, x, y, item.Span is null ? null : LayoutExpr.Eval(item.Span, values)));
            }
        }

        var texts = new List<SceneText>();
        foreach (var rule in window.Texts)
        {
            foreach (var (key, korean) in catalog.TableCells(rule.Table).OrderBy(cell => cell.Key, StringComparer.Ordinal))
            {
                var match = rule.Name.Match(key);
                if (!match.Success)
                {
                    continue;
                }

                if (rule.Place == TextPlace.Title)
                {
                    texts.Add(new SceneText(rule.Table, key, korean, TextPlace.Title, 0, 0, width, 0, window.Ucf, null, null, null));
                    continue;
                }

                if (Resolve(rule, match, key, korean, window, values, boxes, catalog) is { } text)
                {
                    texts.Add(text);
                }
            }
        }

        return new WindowScene(window, width, height, art, texts);
    }

    private static SceneText? Resolve(WindowText rule, System.Text.RegularExpressions.Match match, string key, string korean, StudioWindow window, IReadOnlyDictionary<string, int> values, UiBoxes boxes, StudioCatalog catalog)
    {
        var xExpr = rule.X is null ? null : match.Result(rule.X);
        var yExpr = rule.Y is null ? null : match.Result(rule.Y);
        var wExpr = rule.Width is null ? null : match.Result(rule.Width);
        var hExpr = rule.Height is null ? null : match.Result(rule.Height);
        int span;
        if (rule.WidthSite is not null)
        {
            if (boxes.SiteWidth(rule.WidthSite) is not { } shared)
            {
                return null;
            }

            span = shared;
        }
        else if (wExpr is null || LayoutExpr.Eval(wExpr, values) is not { } measured)
        {
            return null;
        }
        else
        {
            span = measured;
        }

        if (span <= 0)
        {
            return null;
        }

        var rise = hExpr is not null && LayoutExpr.Eval(hExpr, values) is { } tall && tall > 0 ? tall : DefaultTextHeight;
        var left = 0;
        var top = 0;
        if (rule.Place == TextPlace.Box)
        {
            if (xExpr is null || yExpr is null || LayoutExpr.Eval(xExpr, values) is not { } leftValue || LayoutExpr.Eval(yExpr, values) is not { } topValue)
            {
                return null;
            }

            left = leftValue;
            top = topValue;
        }

        var parts = new List<ScenePart> { new(rule.Table, key, korean) };
        foreach (var name in rule.Also ?? [])
        {
            if (catalog.KoreanAt(rule.Table, name) is not { } extra)
            {
                return null;
            }

            parts.Add(new ScenePart(rule.Table, name, extra));
        }

        var movable = rule.Place == TextPlace.Box && xExpr is not null && yExpr is not null && LayoutExpr.IsKey(xExpr) && LayoutExpr.IsKey(yExpr);
        var widthKey = wExpr is not null && rule.WidthSite is null && LayoutExpr.IsKey(wExpr) ? wExpr : null;
        return new SceneText(rule.Table, key, korean, rule.Place, left, top, span, rise, window.Ucf, movable ? xExpr : null, movable ? yExpr : null, widthKey, rule.WidthSite, parts, rule.Format);
    }
}
