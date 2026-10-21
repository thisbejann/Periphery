using Periphery.Core.Interop;

namespace Periphery.Core.Mouse;

/// <summary>
/// A shell colourway. <see cref="Swatch"/> is ATK HUB's swatch colour for it.
/// </summary>
public sealed record MouseSkin(string Name, string Swatch);

/// <summary>
/// The colourway picked for a mouse in ATK HUB's device page. ATK HUB can't read it from the mouse;
/// it saves the choice in its own localStorage under the model name (e.g. "ATK A9 Air" → "Phantom Orange")
/// and shows the first skin in the list until one is picked. Table from ATK HUB 3.1.4
/// (main/app.asar, the device definitions' <c>skin</c> lists).
/// </summary>
public static class AtkMouseSkins
{
    static readonly MouseSkin A9Black = new("Black", "#000000");

    static readonly Dictionary<string, MouseSkin[]> Skins = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ATK A9 Air"] =
        [
            A9Black,
            new("White", "#FFFFFF"),
            new("Night White", "#FFFFFF"),
            new("Phantom Orange", "#F68641"),
        ],
    };

    static string LocalStorageDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ATK-HUB", "Local Storage", "leveldb");

    /// <summary>The model's skin as chosen in ATK HUB, its default if none was chosen, or null for models we have no table for.</summary>
    public static MouseSkin? Find(string modelName)
    {
        if (!Skins.TryGetValue(modelName, out var skins)) return null;
        string? chosen = null;
        try
        {
            chosen = ChromiumLocalStorage.Read(LocalStorageDir, modelName);
        }
        catch (Exception e)
        {
            Log.Warn($"Couldn't read ATK HUB's skin choice: {e.Message}");
        }
        return Resolve(skins, chosen);
    }

    /// <summary>ATK HUB's rule: the saved value if it's in the list, else the first skin.</summary>
    public static MouseSkin Resolve(IReadOnlyList<MouseSkin> skins, string? chosen) =>
        skins.FirstOrDefault(s => string.Equals(s.Name, chosen, StringComparison.Ordinal)) ?? skins[0];

    public static IReadOnlyList<MouseSkin>? For(string modelName) => Skins.GetValueOrDefault(modelName);
}
