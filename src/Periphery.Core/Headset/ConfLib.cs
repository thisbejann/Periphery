using System.Runtime.InteropServices;
using Microsoft.Win32;
using Periphery.Core.Interop;

namespace Periphery.Core.Headset;

/// <summary>Opaque 16-byte device handle filled by GetDeviceById and passed by value to PropertyControl.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct ConfLibDevice
{
    readonly int _a, _b, _c, _d;
}

/// <summary>
/// Binding for C-Media's osConfLib.dll as shipped with MCHOSE HUB (signatures recovered from
/// MCHOSE HUB's koffi declarations). The DLL is not redistributed; it is loaded only from the
/// MCHOSE HUB install, and only when Authenticode-signed by C-Media.
///
/// PropertyControl(device, name, void** value, void** extra, op):
///   op 0 = get: *value must point to a buffer, receives a wide string ("1", "0.920000").
///   op 1 = set: *value must point to a 32-bit integer.
/// </summary>
public sealed unsafe class ConfLib : IDisposable
{
    public const int Render = 0, Capture = 1;
    const byte OpGet = 0, OpSet = 1;
    const int BufferChars = 1024;
    const string Publisher = "C-MEDIA ELECTRONICS INC.";

    /// <summary>Driver interface GUID registered by C-Media "BLK2025" headset drivers.</summary>
    public static readonly Guid CMediaInterface = new("19a9eee1-2ae3-44c2-98a1-019324bc0608");

    readonly IntPtr _lib;
    readonly delegate* unmanaged<Guid, int> _init;
    readonly delegate* unmanaged<int> _uninit;
    readonly delegate* unmanaged<int> _createDeviceList;
    readonly delegate* unmanaged<int, uint*, int> _getDeviceCount;
    readonly delegate* unmanaged<int, int, ConfLibDevice*, int> _getDeviceById;
    readonly delegate* unmanaged<ConfLibDevice, char*, void**, void**, byte, int> _propertyControl;
    readonly object _gate = new();

    ConfLib(IntPtr lib)
    {
        _lib = lib;
        _init = (delegate* unmanaged<Guid, int>)NativeLibrary.GetExport(lib, "ConfLibInitWithGUID");
        _uninit = (delegate* unmanaged<int>)NativeLibrary.GetExport(lib, "ConfLibUnInit");
        _createDeviceList = (delegate* unmanaged<int>)NativeLibrary.GetExport(lib, "CreateDeviceList");
        _getDeviceCount = (delegate* unmanaged<int, uint*, int>)NativeLibrary.GetExport(lib, "GetDeviceCount");
        _getDeviceById = (delegate* unmanaged<int, int, ConfLibDevice*, int>)NativeLibrary.GetExport(lib, "GetDeviceById");
        _propertyControl = (delegate* unmanaged<ConfLibDevice, char*, void**, void**, byte, int>)NativeLibrary.GetExport(lib, "PropertyControl");
    }

    public static string? FindDll()
    {
        var candidates = new List<string>();
        foreach (var root in new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" })
        {
            using var key = Registry.LocalMachine.OpenSubKey(root);
            if (key is null) continue;
            foreach (var name in key.GetSubKeyNames())
            {
                using var app = key.OpenSubKey(name);
                if (app?.GetValue("DisplayName") is not string display || !display.Contains("MCHOSE", StringComparison.OrdinalIgnoreCase)) continue;
                if (app.GetValue("UninstallString") is string uninstall)
                {
                    var dir = Path.GetDirectoryName(uninstall.Trim().Split('"', StringSplitOptions.RemoveEmptyEntries)[0]);
                    if (dir is not null) candidates.Add(Path.Combine(dir, "libs", "osConfLib.dll"));
                }
            }
        }
        candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "MCHOSE HUB", "libs", "osConfLib.dll"));
        return candidates.FirstOrDefault(File.Exists);
    }

    /// <summary>Loads the DLL and binds to the C-Media driver interface; null if unavailable.</summary>
    public static ConfLib? TryOpen()
    {
        var path = FindDll();
        if (path is null) return null;
        try
        {
            if (Authenticode.Verify(path, Publisher) is { } untrusted)
            {
                Log.Warn($"Refused to load {path}: {untrusted}");
                return null;
            }
            var lib = new ConfLib(NativeLibrary.Load(path));
            var rc = lib._init(CMediaInterface);
            if (rc != 0)
            {
                Log.Warn($"ConfLibInitWithGUID returned {rc}");
                lib.Dispose();
                return null;
            }
            Log.Info($"Loaded C-Media ConfLib from {path}");
            return lib;
        }
        catch (Exception ex)
        {
            Log.Error($"Failed to load {path}", ex);
            return null;
        }
    }

    /// <summary>Re-enumerates C-Media endpoints and returns the first render/capture devices.</summary>
    public (ConfLibDevice? Speaker, ConfLibDevice? Mic) Refresh()
    {
        lock (_gate)
        {
            if (_createDeviceList() != 0) return (null, null);
            return (First(Render), First(Capture));
        }
    }

    ConfLibDevice? First(int flow)
    {
        uint count;
        if (_getDeviceCount(flow, &count) != 0 || count == 0) return null;
        ConfLibDevice device;
        return _getDeviceById(flow, 0, &device) == 0 ? device : null;
    }

    public string? Get(ConfLibDevice device, string property)
    {
        lock (_gate)
        {
            var buffer = (char*)NativeMemory.AllocZeroed(BufferChars * sizeof(char));
            var extra = NativeMemory.AllocZeroed(64);
            try
            {
                void* valueSlot = buffer, extraSlot = extra;
                fixed (char* name = property)
                {
                    var rc = _propertyControl(device, name, &valueSlot, &extraSlot, OpGet);
                    return rc == 0 ? ReadTerminated(new ReadOnlySpan<char>(buffer, BufferChars)) : null;
                }
            }
            finally
            {
                NativeMemory.Free(buffer);
                NativeMemory.Free(extra);
            }
        }
    }

    public static string ReadTerminated(ReadOnlySpan<char> buffer)
    {
        var end = buffer.IndexOf('\0');
        return new string(end < 0 ? buffer : buffer[..end]);
    }

    public int? GetInt(ConfLibDevice device, string property) =>
        double.TryParse(Get(device, property), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)
            ? (int)Math.Round(v)
            : null;

    public bool Set(ConfLibDevice device, string property, int value)
    {
        lock (_gate)
        {
            var buffer = (int*)NativeMemory.AllocZeroed(16);
            var extra = NativeMemory.AllocZeroed(64);
            try
            {
                *buffer = value;
                void* valueSlot = buffer, extraSlot = extra;
                fixed (char* name = property)
                {
                    var rc = _propertyControl(device, name, &valueSlot, &extraSlot, OpSet);
                    if (rc != 0) Log.Warn($"ConfLib set {property}={value} failed rc={rc}");
                    return rc == 0;
                }
            }
            finally
            {
                NativeMemory.Free(buffer);
                NativeMemory.Free(extra);
            }
        }
    }

    public void Dispose()
    {
        try { _uninit(); } catch { }
        NativeLibrary.Free(_lib);
    }
}
