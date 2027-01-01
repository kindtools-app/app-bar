using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AppBar.Core.Items;

namespace AppBar.Core.Config;

/// <summary>Pozycja z pliku, której ta wersja nie rozumie: surowy JSON i id znanej pozycji tuż przed nią (null = początek).</summary>
public sealed record UnknownItem(string? AfterId, string Json);

/// <summary>
/// Tekst <c>settings.json</c> ↔ <see cref="AppSettings"/>. Jedna niezrozumiała pozycja (np. rodzaj kafelka z nowszej
/// wersji) nie psuje reszty: jest odkładana i wraca do pliku przy zapisie, więc nowsza wersja nadal ją widzi.
/// </summary>
internal static class SettingsJson
{
    private const string ItemsName = "items", IdName = "id";
    private static readonly JsonWriterOptions Indented = new() { Indented = true };

    /// <exception cref="JsonException">Tekst nie jest plikiem ustawień.</exception>
    public static AppSettings Parse(string json)
    {
        if (JsonNode.Parse(json) is not JsonObject root) throw new JsonException("Brak obiektu ustawień.");
        try
        {
            return Parse(root);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            throw new JsonException(e.Message, e); // np. dwa razy ta sama nazwa pola
        }
    }

    private static AppSettings Parse(JsonObject root)
    {
        var unknown = new List<UnknownItem>();
        if (root[ItemsName] is JsonArray items)
        {
            string? after = null;
            foreach (var node in items.ToList())
            {
                if (node is null) continue;
                if (IsKnown(node))
                {
                    var item = (JsonObject)node;
                    // bez id nie dałoby się zapamiętać miejsca pozycji stojącej za nią
                    if (item[IdName] is not JsonValue id || string.IsNullOrEmpty(id.GetValue<string>())) item[IdName] = BarItem.NewId();
                    after = item[IdName]!.GetValue<string>();
                    continue;
                }
                unknown.Add(new UnknownItem(after, node.ToJsonString()));
                items.Remove(node);
            }
        }
        var s = root.Deserialize(SettingsJsonContext.Default.AppSettings) ?? new AppSettings();
        return s with { UnknownItems = unknown.Count == 0 ? Array.Empty<UnknownItem>() : unknown };
    }

    public static JsonObject ToNode(AppSettings settings)
    {
        var root = JsonSerializer.SerializeToNode(settings, SettingsJsonContext.Default.AppSettings)!.AsObject();
        if (settings.UnknownItems.Count == 0) return root;
        var items = root[ItemsName] as JsonArray;
        if (items is null) root[ItemsName] = items = [];
        // od końca: kilka pozycji za tym samym kafelkiem zachowuje kolejność; kafelek usunięty z paska – na koniec listy
        foreach (var u in settings.UnknownItems.Reverse())
        {
            int at = 0;
            if (u.AfterId is not null)
            {
                int i = settings.Items.ToList().FindIndex(x => x.Id == u.AfterId);
                at = i < 0 ? settings.Items.Count : i + 1;
            }
            items.Insert(at, JsonNode.Parse(u.Json));
        }
        return root;
    }

    public static string Write(AppSettings settings) => Write(ToNode(settings));

    public static string Write(JsonObject root)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, Indented)) root.WriteTo(writer);
        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static bool IsKnown(JsonNode node)
    {
        if (node is not JsonObject o) return false;
        try
        {
            var item = o.Deserialize(SettingsJsonContext.Default.BarItem);
            if (item is null || !Enum.IsDefined(item.Kind)) return false;
            return item.Kind != ItemKind.Action || BarActions.Find(item.ParsingName) is not null;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
