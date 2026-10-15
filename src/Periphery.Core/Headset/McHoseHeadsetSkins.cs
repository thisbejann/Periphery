using System.Text.Json;

namespace Periphery.Core.Headset;

/// <summary>
/// A headset colourway. <see cref="Image"/> names a product shot bundled with the app (Assets/Headsets/*.png);
/// <see cref="Swatch"/> is the shell's dominant colour.
/// </summary>
public sealed record HeadsetSkin(string Name, string Swatch, string Image);

/// <summary>
/// The colourway picked for a headset in MCHOSE HUB. Like ATK HUB, it can't read it from the device; it keeps
/// the choice in files/config/mc_main_store_key.json: each connected product in <c>webIndexList</c> has a
/// <c>colorList</c> (colour id + CDN picture) and <c>checkIndex</c>, the picked entry. Images are the CDN's
/// configCenter/assets/img/headset/*.png, cropped.
/// </summary>
public static class McHoseHeadsetSkins
{
    static readonly Dictionary<string, HeadsetSkin> Skins = new(StringComparer.OrdinalIgnoreCase)
    {
        ["color-white"] = new("White Silver", "#E4E6EA", "v9pro-white-silver"),
        ["color-blue-headset"] = new("White Blue", "#5B9BEA", "v9-white-blue"),
        ["color-red-black"] = new("Black Red", "#D0202A", "v9pro-black-red"),
        ["color-black"] = new("Black", "#000000", "v9-black"),
        ["color-red"] = new("Red", "#E0207A", "v9pro-red"),
        ["color-pink-sea-v9t"] = new("Pink Sea", "#F4AFC8", "v9-pink-sea"),
    };

    static string StorePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MCHOSEHUB", "files", "config", "mc_main_store_key.json");

    /// <summary>The colourway MCHOSE HUB shows for this headset, or null if it hasn't seen it or we don't ship its picture.</summary>
    public static HeadsetSkin? Find(string productName)
    {
        try
        {
            return File.Exists(StorePath) ? Resolve(File.ReadAllText(StorePath), productName) : null;
        }
        catch (Exception e)
        {
            Log.Warn($"Couldn't read MCHOSE HUB's colour choice: {e.Message}");
            return null;
        }
    }

    public static HeadsetSkin? Resolve(string storeJson, string productName)
    {
        using var doc = JsonDocument.Parse(storeJson);
        if (!doc.RootElement.TryGetProperty("webIndexList", out var list) || list.ValueKind != JsonValueKind.Array) return null;
        foreach (var product in list.EnumerateArray())
        {
            if (!string.Equals(product.TryGetProperty("productName", out var n) ? n.GetString() : null, productName,
                    StringComparison.OrdinalIgnoreCase)) continue;
            if (!product.TryGetProperty("colorList", out var colors) || colors.ValueKind != JsonValueKind.Array || colors.GetArrayLength() == 0)
                return null;
            int index = product.TryGetProperty("checkIndex", out var c) && c.TryGetInt32(out var i) && i >= 0 && i < colors.GetArrayLength() ? i : 0;
            var color = colors[index].TryGetProperty("color", out var id) ? id.GetString() : null;
            return color is not null ? Skins.GetValueOrDefault(color) : null;
        }
        return null;
    }
}
