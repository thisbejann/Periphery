using System.Text.Json;
using System.Text.Json.Serialization;

namespace Periphery.Core.Mouse;

public sealed record AtkMouseModel(string Name, MouseSensor Sensor);

/// <summary>
/// Maps the (cid, mid) pair a Compx dongle reports for its paired mouse to a model name and sensor.
/// Table extracted from ATK HUB 3.1.4 device definitions (atk_mice.json).
/// </summary>
public static class AtkMouseCatalog
{
    static readonly Lazy<IReadOnlyDictionary<string, AtkMouseModel>> Models = new(Load);

    public static AtkMouseModel? Find(byte cid, byte mid) =>
        Models.Value.TryGetValue($"{cid},{mid}", out var model) ? model : null;

    static IReadOnlyDictionary<string, AtkMouseModel> Load()
    {
        using var stream = typeof(AtkMouseCatalog).Assembly.GetManifestResourceStream("Periphery.Core.atk_mice.json")
            ?? throw new InvalidOperationException("atk_mice.json resource missing");
        var raw = JsonSerializer.Deserialize(stream, AtkMouseJson.Default.DictionaryStringEntry) ?? [];
        return raw.ToDictionary(
            kv => kv.Key,
            kv => new AtkMouseModel(kv.Value.name, Enum.TryParse<MouseSensor>(kv.Value.sensor, out var s) ? s : MouseSensor.Unknown));
    }

    internal sealed record Entry(string name, string? sensor);
}

[JsonSerializable(typeof(Dictionary<string, AtkMouseCatalog.Entry>))]
sealed partial class AtkMouseJson : JsonSerializerContext;
