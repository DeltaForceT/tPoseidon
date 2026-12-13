using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace tPoseidon.Core.Content;

public static partial class PackWriter
{
    [GeneratedRegex(@"^-?(0|[1-9][0-9]{0,17})(\.[0-9]{1,9})?$", RegexOptions.CultureInvariant)]
    private static partial Regex NumberPattern();

    public static string Write(ContentPack pack)
    {
        ArgumentNullException.ThrowIfNull(pack);
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            json.WriteStartObject();
            json.WriteString("format", PackReader.FormatName);
            json.WriteNumber("formatVersion", PackReader.SupportedFormatVersion);
            json.WriteString("id", pack.Id);
            json.WriteString("name", pack.Name);
            json.WriteNumber("version", pack.Version);
            json.WriteString("author", pack.Author);
            json.WriteString("description", pack.Description);
            WriteClaims(json, pack);
            WriteTables(json, pack);
            WriteRowLikes(json, pack);
            WriteGeometry(json, pack);
            WriteFiles(json, pack);
            json.WriteEndObject();
        }

        return new UTF8Encoding(false).GetString(stream.ToArray()) + "\n";
    }

    public static void WriteFile(ContentPack pack, string path)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentException.ThrowIfNullOrEmpty(path);
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, Write(pack), new UTF8Encoding(false));
        File.Move(temporary, path, overwrite: true);
    }

    private static void WriteClaims(Utf8JsonWriter json, ContentPack pack)
    {
        json.WriteStartObject("claims");
        foreach (var (table, ranges) in pack.Claims.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            json.WriteStartArray(table);
            foreach (var range in ranges.OrderBy(range => range.From))
            {
                json.WriteStartArray();
                json.WriteNumberValue(range.From);
                json.WriteNumberValue(range.To);
                json.WriteEndArray();
            }

            json.WriteEndArray();
        }

        json.WriteEndObject();
    }

    private static void WriteTables(Utf8JsonWriter json, ContentPack pack)
    {
        json.WriteStartObject("tables");
        foreach (var table in pack.Tables)
        {
            json.WriteStartObject(table.Name);
            if (table.Like is not null) json.WriteString("like", table.Like);
            json.WriteStartArray("rows");
            foreach (var row in table.Rows) WriteRow(json, row);
            json.WriteEndArray();
            if (table.Overrides.Count > 0)
            {
                json.WriteStartArray("override");
                foreach (var row in table.Overrides) WriteRow(json, row);
                json.WriteEndArray();
            }

            if (table.Removals.Count > 0)
            {
                json.WriteStartArray("remove");
                foreach (var removal in table.Removals) WriteCell(json, removal.Key);
                json.WriteEndArray();
            }

            json.WriteEndObject();
        }

        json.WriteEndObject();
    }

    private static void WriteRow(Utf8JsonWriter json, PackRow row)
    {
        json.WriteStartObject();
        foreach (var cell in row.Cells)
        {
            json.WritePropertyName(cell.Column);
            WriteCell(json, cell.Value);
        }

        json.WriteEndObject();
    }

    private static void WriteCell(Utf8JsonWriter json, string value)
    {
        if (NumberPattern().IsMatch(value)) json.WriteRawValue(value);
        else json.WriteStringValue(value);
    }

    private static void WriteRowLikes(Utf8JsonWriter json, ContentPack pack)
    {
        json.WriteStartObject("rowLike");
        foreach (var like in pack.RowLikes) json.WriteString(like.Target, like.Source);
        json.WriteEndObject();
    }

    private static void WriteGeometry(Utf8JsonWriter json, ContentPack pack)
    {
        json.WriteStartObject("geometry");
        foreach (var map in pack.Geometry.OrderBy(map => map.MapId))
        {
            json.WriteStartObject(map.MapId.ToString(CultureInfo.InvariantCulture));
            json.WriteStartArray("points");
            foreach (var point in map.Points)
            {
                json.WriteStartObject();
                json.WriteNumber("id", point.Id);
                json.WriteNumber("type", point.Type);
                json.WriteNumber("param", point.Param);
                json.WriteNumber("x", point.X);
                json.WriteNumber("y", point.Y);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteStartArray("regions");
            foreach (var region in map.Regions)
            {
                json.WriteStartObject();
                json.WriteNumber("id", region.Id);
                json.WriteNumber("type", region.Type);
                json.WriteNumber("param", region.Param);
                json.WriteNumber("x1", region.X1);
                json.WriteNumber("y1", region.Y1);
                json.WriteNumber("x2", region.X2);
                json.WriteNumber("y2", region.Y2);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteStartArray("removePoints");
            foreach (var removal in map.RemovePoints)
            {
                if (removal.Type is { } type)
                {
                    json.WriteStartObject();
                    json.WriteNumber("id", removal.Id);
                    json.WriteNumber("type", type);
                    json.WriteEndObject();
                }
                else
                {
                    json.WriteNumberValue(removal.Id);
                }
            }

            json.WriteEndArray();
            if (map.RemoveRegions.Count > 0)
            {
                json.WriteStartArray("removeRegions");
                foreach (var id in map.RemoveRegions) json.WriteNumberValue(id);
                json.WriteEndArray();
            }

            json.WriteEndObject();
        }

        json.WriteEndObject();
    }

    private static void WriteFiles(Utf8JsonWriter json, ContentPack pack)
    {
        json.WriteStartArray("files");
        foreach (var file in pack.Files)
        {
            json.WriteStartObject();
            json.WriteString("path", file.Path);
            json.WriteNumber("size", file.Size);
            json.WriteString("sha256", file.Sha256);
            json.WriteEndObject();
        }

        json.WriteEndArray();
    }
}
