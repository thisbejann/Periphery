namespace Periphery.Core.Keyboard;

/// <summary>
/// Model names for keyboards whose USB product string is generic. EVision boards share product IDs;
/// ATK HUB tells 320F:5055 boards apart by product string.
/// </summary>
public static class KeyboardCatalog
{
    static readonly Dictionary<(int VendorId, int ProductId, string ProductName), string> Models = new()
    {
        [(0x320F, 0x5055, "RGB Keyboard")] = "FEKER IK75",
    };

    public static string? Find(int vendorId, int productId, string? productName) =>
        productName is not null && Models.TryGetValue((vendorId, productId, productName), out var model) ? model : null;
}
