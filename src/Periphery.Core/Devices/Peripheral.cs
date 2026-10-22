namespace Periphery.Core.Devices;

public enum PeripheralKind { Mouse, Keyboard, Headset }

/// <summary>A detected peripheral. Concrete types expose their own read/apply methods.</summary>
public abstract class Peripheral : IDisposable
{
    /// <summary>Stable identity used to diff device scans (e.g. HID container path).</summary>
    public abstract string Id { get; }
    public abstract PeripheralKind Kind { get; }
    public abstract string Name { get; }
    /// <summary>Short description of how it is controlled, e.g. "ATK HUB protocol · 8K dongle".</summary>
    public abstract string Detail { get; }

    public abstract void Dispose();
}

/// <summary>A device we can see but have no vendor protocol for.</summary>
public sealed class UnsupportedPeripheral(string id, PeripheralKind kind, string name, string detail) : Peripheral
{
    public override string Id => id;
    public override PeripheralKind Kind => kind;
    public override string Name => name;
    public override string Detail => detail;

    public override void Dispose() { }
}
