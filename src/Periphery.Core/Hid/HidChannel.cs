using HidSharp;

namespace Periphery.Core.Hid;

public sealed class DeviceGoneException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// One open HID top-level collection with serialized request/response transactions.
/// Vendor protocols here are strictly "write a report, wait for the matching input report".
/// </summary>
public sealed class HidChannel : IDisposable
{
    readonly HidStream _stream;
    readonly SemaphoreSlim _gate = new(1, 1);
    readonly int _inputLength;

    HidChannel(HidDevice device, HidStream stream)
    {
        Device = device;
        _stream = stream;
        _inputLength = Math.Max(device.GetMaxInputReportLength(), 1);
    }

    public HidDevice Device { get; }

    public static HidChannel? TryOpen(HidDevice device)
    {
        try
        {
            return device.TryOpen(out HidStream stream) ? new HidChannel(device, stream) : null;
        }
        catch (Exception ex)
        {
            Log.Warn($"Open failed for {device.DevicePath}: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Writes <paramref name="report"/> (byte 0 = report id) and returns the first input report
    /// accepted by <paramref name="match"/>, or null on timeout after all attempts.
    /// </summary>
    public Task<byte[]?> TransactAsync(byte[] report, Func<byte[], bool> match, int timeoutMs = 1000, int attempts = 2)
        => Task.Run(async () =>
        {
            await _gate.WaitAsync().ConfigureAwait(false);
            try
            {
                for (int attempt = 0; attempt < attempts; attempt++)
                {
                    var reply = WriteAndWait(report, match, timeoutMs);
                    if (reply is not null) return reply;
                }
                return null;
            }
            finally
            {
                _gate.Release();
            }
        });

    byte[]? WriteAndWait(byte[] report, Func<byte[], bool> match, int timeoutMs)
    {
        try
        {
            var buffer = new byte[_inputLength];
            DiscardPending(buffer);
            _stream.Write(report);
            var deadline = Environment.TickCount64 + timeoutMs;
            while (true)
            {
                var remaining = deadline - Environment.TickCount64;
                if (remaining <= 0) return null;
                _stream.ReadTimeout = (int)remaining;
                int n;
                try { n = _stream.Read(buffer, 0, buffer.Length); }
                catch (TimeoutException) { return null; }
                var reply = buffer.AsSpan(0, n).ToArray();
                if (match(reply)) return reply;
            }
        }
        catch (IOException ex)
        {
            throw new DeviceGoneException($"{Device.GetFriendlyName()} disconnected", ex);
        }
        catch (ObjectDisposedException ex)
        {
            throw new DeviceGoneException("Device channel closed", ex);
        }
    }

    /// <summary>
    /// Windows hands every input report to every open handle, so replies to other programs' requests (and the
    /// device's own pushes) queue up in ours. Drop them, so the first match after our write answers us.
    /// </summary>
    void DiscardPending(byte[] buffer)
    {
        // Bounded: Windows buffers 32 reports per handle by default; a device that never stops talking can't stall us.
        for (int i = 0; i < 64; i++)
        {
            _stream.ReadTimeout = 1;
            try { _ = _stream.Read(buffer, 0, buffer.Length); }
            catch (TimeoutException) { return; }
        }
    }

    public void Dispose()
    {
        _stream.Dispose();
        _gate.Dispose();
    }
}
