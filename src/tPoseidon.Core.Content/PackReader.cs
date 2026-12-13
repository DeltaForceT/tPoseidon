using System.Globalization;
using System.Text.RegularExpressions;

namespace tPoseidon.Core.Content;

public sealed record PackReadResult(ContentPack? Pack, IReadOnlyList<PackIssue> Issues)
{
    public bool HasErrors => Issues.Any(issue => issue.Severity == IssueSeverity.Error);
}

public static partial class PackReader
{
    public const string FormatName = "tposeidon-content";
    public const int SupportedFormatVersion = 1;
    public const int MaxFileBytes = 8 * 1024 * 1024;
    public const int MaxRows = 50_000;
    public const int MaxPackVersion = 1_000_000;
    public const int MaxCoordinate = 65535;
    public const string FileSuffix = ".tpack.json";

    private static readonly string[] TopLevel = ["format", "formatVersion", "id", "name", "version", "author", "description", "claims", "tables", "rowLike", "geometry", "files"];

    [GeneratedRegex("^[a-z0-9-]{1,40}$", RegexOptions.CultureInvariant)]
    private static partial Regex PackIdPattern();

    [GeneratedRegex("^[A-Za-z0-9_]{1,64}$", RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();

    public static PackReadResult ReadFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var label = Path.GetFileName(path);
        var info = new FileInfo(path);
        if (info.Length > MaxFileBytes)
        {
            return Refuse(label, ContentMessages.TooLarge, [info.Length.ToString(CultureInfo.InvariantCulture), MaxFileBytes.ToString(CultureInfo.InvariantCulture)]);
        }

        return Read(File.ReadAllText(path), path);
    }

    public static PackReadResult Read(string text, string sourcePath)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(sourcePath);
        var label = Path.GetFileName(sourcePath);
        if (label.EndsWith(FileSuffix, StringComparison.OrdinalIgnoreCase)) label = label[..^FileSuffix.Length];
        JsonNode root;
        try
        {
            root = PackJson.Parse(text);
        }
        catch (JsonSyntaxException ex)
        {
            return new PackReadResult(null, [new PackIssue(IssueSeverity.Error, ex.Key, ex.Args, label, null, null, null, ex.Line, ex.Column)]);
        }

        var issues = new List<PackIssue>();
        var reader = new Reader(label, issues);
        var pack = reader.Build(root, sourcePath);
        return new PackReadResult(issues.Any(issue => issue.Severity == IssueSeverity.Error) ? null : pack, issues);
    }

    private static PackReadResult Refuse(string label, string key, string[] args) =>
        new(null, [new PackIssue(IssueSeverity.Error, key, args, label)]);

    private sealed class Reader(string initialLabel, List<PackIssue> issues)
    {
        private readonly string _label = initialLabel;
        private string _pack = initialLabel;

        public ContentPack? Build(JsonNode root, string sourcePath)
        {
            CheckDuplicates(root);
            if (root.Kind != JsonKind.Record)
            {
                Error(ContentMessages.NotAnObject, root, ["pack"]);
                return null;
            }

            foreach (var member in root.Members)
            {
                if (!TopLevel.Contains(member.Name, StringComparer.Ordinal))
                {
                    Error(ContentMessages.FieldUnknown, member.Line, member.Column, [member.Name]);
                }
            }

            var id = Text(root, "id", required: true);
            if (id is not null)
            {
                if (!PackIdPattern().IsMatch(id))
                {
                    var at = root.Find("id")!;
                    Error(ContentMessages.PackIdBad, at.Value, [id]);
                }
                else
                {
                    _pack = id;
                }
            }

            var format = Text(root, "format", required: true);
            if (format is not null && !string.Equals(format, FormatName, StringComparison.Ordinal))
            {
                Error(ContentMessages.FormatUnknown, root.Find("format")!.Value, [FormatName, format]);
            }

            var formatVersion = Whole(root, "formatVersion", required: true, 1, int.MaxValue);
            if (formatVersion is { } fv && fv != SupportedFormatVersion)
            {
                Error(ContentMessages.FormatVersionUnsupported, root.Find("formatVersion")!.Value, [fv.ToString(CultureInfo.InvariantCulture), SupportedFormatVersion.ToString(CultureInfo.InvariantCulture)]);
            }

            var name = Text(root, "name", required: true) ?? string.Empty;
            var version = Whole(root, "version", required: true, 1, MaxPackVersion, ContentMessages.PackVersionBad) ?? 0;
            var author = Text(root, "author", required: false) ?? string.Empty;
            var description = Text(root, "description", required: false) ?? string.Empty;
            var claims = ReadClaims(root.Find("claims"));
            var tables = ReadTables(root.Find("tables"));
            var rowLikes = ReadRowLikes(root.Find("rowLike"));
            var geometry = ReadGeometry(root.Find("geometry"));
            var files = ReadFiles(root.Find("files"));
            var rows = tables.Sum(table => table.Rows.Count);
            if (rows > MaxRows)
            {
                Error(ContentMessages.TooManyRows, 1, 1, [rows.ToString(CultureInfo.InvariantCulture), MaxRows.ToString(CultureInfo.InvariantCulture)]);
            }

            return new ContentPack(id ?? _label, name, version, author, description, claims, tables, rowLikes, geometry, files, sourcePath);
        }

        private void CheckDuplicates(JsonNode node)
        {
            if (node.Kind == JsonKind.Record)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var member in node.Members)
                {
                    if (!seen.Add(member.Name))
                    {
                        Error(ContentMessages.JsonDuplicateMember, member.Line, member.Column, [member.Name]);
                    }

                    CheckDuplicates(member.Value);
                }
            }
            else if (node.Kind == JsonKind.List)
            {
                foreach (var item in node.Items) CheckDuplicates(item);
            }
        }

        private void Error(string key, JsonNode node, string[] args, string? table = null, string? rowKey = null, string? column = null) =>
            issues.Add(new PackIssue(IssueSeverity.Error, key, args, _pack, table, rowKey, column, node.Line, node.Column));

        private void Error(string key, int line, int column, string[] args, string? table = null, string? rowKey = null, string? columnName = null) =>
            issues.Add(new PackIssue(IssueSeverity.Error, key, args, _pack, table, rowKey, columnName, line, column));

        private string? Text(JsonNode owner, string name, bool required)
        {
            var member = owner.Find(name);
            if (member is null)
            {
                if (required) Error(ContentMessages.FieldMissing, owner, [name]);
                return null;
            }

            if (member.Value.Kind != JsonKind.Text)
            {
                Error(ContentMessages.FieldType, member.Value, [name, "text"]);
                return null;
            }

            return member.Value.Text;
        }

        private int? Whole(JsonNode owner, string name, bool required, int min, int max, string? rangeKey = null)
        {
            var member = owner.Find(name);
            if (member is null)
            {
                if (required) Error(ContentMessages.FieldMissing, owner, [name]);
                return null;
            }

            if (member.Value.Kind != JsonKind.Number || !int.TryParse(member.Value.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) || value < min || value > max)
            {
                if (rangeKey is not null) Error(rangeKey, member.Value, [max.ToString(CultureInfo.InvariantCulture)]);
                else Error(ContentMessages.FieldType, member.Value, [name, "a whole number"]);
                return null;
            }

            return value;
        }

        private Dictionary<string, IReadOnlyList<PackIdRange>> ReadClaims(JsonMember? member)
        {
            var result = new Dictionary<string, IReadOnlyList<PackIdRange>>(StringComparer.Ordinal);
            if (member is null) return result;
            if (member.Value.Kind != JsonKind.Record)
            {
                Error(ContentMessages.FieldType, member.Value, ["claims", "an object"]);
                return result;
            }

            foreach (var table in member.Value.Members)
            {
                var ranges = new List<PackIdRange>();
                if (table.Value.Kind != JsonKind.List)
                {
                    Error(ContentMessages.ClaimRangeBad, table.Value, [table.Name], table.Name);
                    continue;
                }

                foreach (var item in table.Value.Items)
                {
                    if (item.Kind == JsonKind.List && item.Items.Count == 2
                        && long.TryParse(item.Items[0].Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var from)
                        && long.TryParse(item.Items[1].Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var to)
                        && item.Items[0].Kind == JsonKind.Number && item.Items[1].Kind == JsonKind.Number && from >= 0 && from <= to)
                    {
                        ranges.Add(new PackIdRange(from, to));
                    }
                    else
                    {
                        Error(ContentMessages.ClaimRangeBad, item, [Describe(item)], table.Name);
                    }
                }

                result[table.Name] = ranges;
            }

            return result;
        }

        private static string Describe(JsonNode node) => node.Kind switch
        {
            JsonKind.List => "[" + string.Join(", ", node.Items.Select(Describe)) + "]",
            JsonKind.Text or JsonKind.Number or JsonKind.Flag => node.Text,
            _ => node.Kind.ToString(),
        };

        private List<PackTable> ReadTables(JsonMember? member)
        {
            var tables = new List<PackTable>();
            if (member is null) return tables;
            if (member.Value.Kind != JsonKind.Record)
            {
                Error(ContentMessages.FieldType, member.Value, ["tables", "an object"]);
                return tables;
            }

            foreach (var entry in member.Value.Members)
            {
                if (!NamePattern().IsMatch(entry.Name))
                {
                    Error(ContentMessages.TableNameBad, entry.Line, entry.Column, [entry.Name]);
                    continue;
                }

                if (entry.Value.Kind != JsonKind.Record)
                {
                    Error(ContentMessages.NotAnObject, entry.Value, [entry.Name], entry.Name);
                    continue;
                }

                foreach (var field in entry.Value.Members)
                {
                    if (field.Name is not ("like" or "rows" or "override" or "remove"))
                    {
                        Error(ContentMessages.FieldUnknown, field.Line, field.Column, [field.Name], entry.Name);
                    }
                }

                string? like = null;
                if (entry.Value.Find("like") is { } likeMember)
                {
                    if (likeMember.Value.Kind == JsonKind.Text && NamePattern().IsMatch(likeMember.Value.Text)) like = likeMember.Value.Text;
                    else Error(ContentMessages.TableNameBad, likeMember.Value, [likeMember.Value.Text], entry.Name);
                }

                var rows = new List<PackRow>();
                if (entry.Value.Find("rows") is { } rowsMember)
                {
                    if (rowsMember.Value.Kind != JsonKind.List)
                    {
                        Error(ContentMessages.FieldType, rowsMember.Value, ["rows", "an array"], entry.Name);
                    }
                    else
                    {
                        foreach (var rowNode in rowsMember.Value.Items)
                        {
                            var row = ReadRow(rowNode, entry.Name);
                            if (row is not null) rows.Add(row);
                        }
                    }
                }

                var overrides = new List<PackRow>();
                if (entry.Value.Find("override") is { } overrideMember)
                {
                    if (overrideMember.Value.Kind != JsonKind.List) Error(ContentMessages.FieldType, overrideMember.Value, ["override", "an array"], entry.Name);
                    else foreach (var rowNode in overrideMember.Value.Items) if (ReadRow(rowNode, entry.Name) is { } overrideRow) overrides.Add(overrideRow);
                }

                var removals = new List<PackRemoval>();
                if (entry.Value.Find("remove") is { } removeMember)
                {
                    if (removeMember.Value.Kind != JsonKind.List) Error(ContentMessages.FieldType, removeMember.Value, ["remove", "an array"], entry.Name);
                    else
                    {
                        foreach (var keyNode in removeMember.Value.Items)
                        {
                            if (keyNode.Kind is JsonKind.Number or JsonKind.Text) removals.Add(new PackRemoval(keyNode.Text.Trim(), keyNode.Line, keyNode.Column));
                            else Error(ContentMessages.ValueType, keyNode, ["remove"], entry.Name);
                        }
                    }
                }

                tables.Add(new PackTable(entry.Name, like, rows, entry.Line, entry.Column) { Overrides = overrides, Removals = removals });
            }

            return tables;
        }

        private PackRow? ReadRow(JsonNode node, string table)
        {
            if (node.Kind != JsonKind.Record)
            {
                Error(ContentMessages.RowNotObject, node, [], table);
                return null;
            }

            var cells = new List<PackCell>();
            foreach (var member in node.Members)
            {
                if (!NamePattern().IsMatch(member.Name))
                {
                    Error(ContentMessages.ColumnNameBad, member.Line, member.Column, [member.Name], table, null, member.Name);
                    continue;
                }

                var value = member.Value;
                switch (value.Kind)
                {
                    case JsonKind.Text:
                    case JsonKind.Number:
                        cells.Add(new PackCell(member.Name, value.Text, member.Line, member.Column));
                        break;
                    case JsonKind.Flag:
                        cells.Add(new PackCell(member.Name, value.Text == "true" ? "1" : "0", member.Line, member.Column));
                        break;
                    default:
                        Error(ContentMessages.ValueType, value, [member.Name], table, null, member.Name);
                        break;
                }
            }

            return new PackRow(node.Line, node.Column, cells);
        }

        private List<PackRowLike> ReadRowLikes(JsonMember? member)
        {
            var result = new List<PackRowLike>();
            if (member is null) return result;
            if (member.Value.Kind != JsonKind.Record)
            {
                Error(ContentMessages.FieldType, member.Value, ["rowLike", "an object"]);
                return result;
            }

            foreach (var entry in member.Value.Members)
            {
                if (entry.Value.Kind != JsonKind.Text || !IsTableKey(entry.Name) || !IsTableKey(entry.Value.Text))
                {
                    Error(ContentMessages.RowLikeFormat, entry.Line, entry.Column, [entry.Name]);
                    continue;
                }

                result.Add(new PackRowLike(entry.Name, entry.Value.Text, entry.Line, entry.Column));
            }

            return result;
        }

        private static bool IsTableKey(string text)
        {
            var colon = text.IndexOf(':', StringComparison.Ordinal);
            return colon > 0 && colon < text.Length - 1 && NamePattern().IsMatch(text[..colon]);
        }

        private List<PackMapGeometry> ReadGeometry(JsonMember? member)
        {
            var result = new List<PackMapGeometry>();
            if (member is null) return result;
            if (member.Value.Kind != JsonKind.Record)
            {
                Error(ContentMessages.FieldType, member.Value, ["geometry", "an object"]);
                return result;
            }

            foreach (var map in member.Value.Members)
            {
                if (!int.TryParse(map.Name, NumberStyles.None, CultureInfo.InvariantCulture, out var mapId))
                {
                    Error(ContentMessages.GeometryMapBad, map.Line, map.Column, [map.Name]);
                    continue;
                }

                if (map.Value.Kind != JsonKind.Record)
                {
                    Error(ContentMessages.NotAnObject, map.Value, [map.Name]);
                    continue;
                }

                var points = new List<PackPoint>();
                var regions = new List<PackRegion>();
                var removals = new List<PackPointRemoval>();
                var regionRemovals = new List<int>();
                foreach (var field in map.Value.Members)
                {
                    switch (field.Name)
                    {
                        case "points": ReadList(field, item => ReadPoint(item, points)); break;
                        case "regions": ReadList(field, item => ReadRegion(item, regions)); break;
                        case "removePoints": ReadList(field, item => ReadPointRemoval(item, mapId, removals)); break;
                        case "removeRegions": ReadList(field, item => ReadRemoval(item, mapId, regionRemovals)); break;
                        default: Error(ContentMessages.FieldUnknown, field.Line, field.Column, [field.Name]); break;
                    }
                }

                result.Add(new PackMapGeometry(mapId, points, regions, removals, map.Line, map.Column) { RemoveRegions = regionRemovals });
            }

            return result;
        }

        private void ReadList(JsonMember field, Action<JsonNode> each)
        {
            if (field.Value.Kind != JsonKind.List)
            {
                Error(ContentMessages.FieldType, field.Value, [field.Name, "an array"]);
                return;
            }

            foreach (var item in field.Value.Items) each(item);
        }

        private int? Coordinate(JsonNode owner, string name, string kind)
        {
            var member = owner.Find(name);
            if (member is null)
            {
                Error(ContentMessages.FieldMissing, owner, [name]);
                return null;
            }

            if (member.Value.Kind != JsonKind.Number || !int.TryParse(member.Value.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value > MaxCoordinate)
            {
                Error(ContentMessages.GeometryFieldBad, member.Value, [kind, name, "0", MaxCoordinate.ToString(CultureInfo.InvariantCulture)]);
                return null;
            }

            return value;
        }

        private void ReadPoint(JsonNode node, List<PackPoint> points)
        {
            if (node.Kind != JsonKind.Record)
            {
                Error(ContentMessages.NotAnObject, node, ["point"]);
                return;
            }

            var id = Coordinate(node, "id", "point");
            var type = Coordinate(node, "type", "point");
            var param = Coordinate(node, "param", "point");
            var x = Coordinate(node, "x", "point");
            var y = Coordinate(node, "y", "point");
            if (id is { } a && type is { } b && param is { } c && x is { } d && y is { } e) points.Add(new PackPoint(a, b, c, d, e, node.Line, node.Column));
        }

        private void ReadRegion(JsonNode node, List<PackRegion> regions)
        {
            if (node.Kind != JsonKind.Record)
            {
                Error(ContentMessages.NotAnObject, node, ["region"]);
                return;
            }

            var id = Coordinate(node, "id", "region");
            var type = Coordinate(node, "type", "region");
            var param = Coordinate(node, "param", "region");
            var x1 = Coordinate(node, "x1", "region");
            var y1 = Coordinate(node, "y1", "region");
            var x2 = Coordinate(node, "x2", "region");
            var y2 = Coordinate(node, "y2", "region");
            if (id is { } a && type is { } b && param is { } c && x1 is { } d && y1 is { } e && x2 is { } f && y2 is { } g)
            {
                regions.Add(new PackRegion(a, b, c, d, e, f, g, node.Line, node.Column));
            }
        }

        private void ReadPointRemoval(JsonNode node, int mapId, List<PackPointRemoval> removals)
        {
            if (node.Kind == JsonKind.Record)
            {
                var id = Coordinate(node, "id", "removePoints");
                var type = Coordinate(node, "type", "removePoints");
                if (id is { } a && type is { } b) removals.Add(new PackPointRemoval(a, b));
                return;
            }

            if (node.Kind == JsonKind.Number && int.TryParse(node.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number <= MaxCoordinate)
            {
                removals.Add(new PackPointRemoval(number, null));
                return;
            }

            Error(ContentMessages.GeometryRemoveBad, node, [mapId.ToString(CultureInfo.InvariantCulture)]);
        }

        private void ReadRemoval(JsonNode node, int mapId, List<int> removals)
        {
            if (node.Kind == JsonKind.Number && int.TryParse(node.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id <= MaxCoordinate)
            {
                removals.Add(id);
                return;
            }

            Error(ContentMessages.GeometryRemoveBad, node, [mapId.ToString(CultureInfo.InvariantCulture)]);
        }

        private List<PackFile> ReadFiles(JsonMember? member)
        {
            var result = new List<PackFile>();
            if (member is null) return result;
            if (member.Value.Kind != JsonKind.List)
            {
                Error(ContentMessages.FieldType, member.Value, ["files", "an array"]);
                return result;
            }

            foreach (var item in member.Value.Items)
            {
                if (item.Kind != JsonKind.Record)
                {
                    Error(ContentMessages.NotAnObject, item, ["file"]);
                    continue;
                }

                var path = Text(item, "path", required: true);
                var sha = Text(item, "sha256", required: true);
                long size = -1;
                var sizeMember = item.Find("size");
                if (sizeMember is null) Error(ContentMessages.FieldMissing, item, ["size"]);
                else if (sizeMember.Value.Kind != JsonKind.Number || !long.TryParse(sizeMember.Value.Text, NumberStyles.None, CultureInfo.InvariantCulture, out size)) Error(ContentMessages.FieldType, sizeMember.Value, ["size", "a whole number"]);
                if (path is not null && sha is not null && size >= 0) result.Add(new PackFile(path, size, sha, item.Line, item.Column));
            }

            return result;
        }
    }
}
