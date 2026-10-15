using System.Buffers.Binary;
using System.Text;

namespace Periphery.Core.Interop;

/// <summary>
/// Read-only access to an Electron app's <c>localStorage</c> (Chromium keeps it in a LevelDB under
/// <c>Local Storage\leveldb</c>). Just enough LevelDB to read it: sorted tables (.ldb, Snappy blocks)
/// and the write-ahead log (.log). Safe to call while the app is running; it never writes or locks.
/// </summary>
public static class ChromiumLocalStorage
{
    /// <summary>The value stored under <paramref name="key"/> for the <c>file://</c> origin, or null.</summary>
    public static string? Read(string leveldbDir, string key, string origin = "file://")
    {
        if (!Directory.Exists(leveldbDir)) return null;
        // Chromium's key layout: "_" + origin + "\0" + 0x01 (Latin-1 key) + key.
        var wanted = Encoding.Latin1.GetBytes($"_{origin}\0\u0001{key}");
        byte[]? latest = null;
        ulong latestSeq = 0;
        foreach (var file in Directory.EnumerateFiles(leveldbDir))
        {
            var ext = Path.GetExtension(file);
            if (ext is not (".ldb" or ".log")) continue;
            byte[] data;
            try
            {
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                data = new byte[stream.Length];
                stream.ReadExactly(data);
            }
            catch (IOException) { continue; }
            catch (UnauthorizedAccessException) { continue; }

            try
            {
                foreach (var (k, seq, value) in ext == ".ldb" ? Table(data) : WriteAheadLog(data))
                    if (seq >= latestSeq && k.AsSpan().SequenceEqual(wanted))
                    {
                        latestSeq = seq;
                        latest = value;
                    }
            }
            catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException or InvalidDataException)
            {
                Log.Warn($"Skipping unreadable LevelDB file {Path.GetFileName(file)}: {e.Message}");
            }
        }
        return latest is null ? null : DecodeValue(latest);
    }

    /// <summary>Values carry a one-byte format tag: 0 = UTF-16LE, 1 = Latin-1. A deletion is an empty value.</summary>
    public static string? DecodeValue(byte[] value) => value.Length == 0 ? null : value[0] switch
    {
        0 => Encoding.Unicode.GetString(value, 1, value.Length - 1),
        1 => Encoding.Latin1.GetString(value, 1, value.Length - 1),
        _ => null,
    };

    // ---------------------------------------------------------------- tables (.ldb)

    static IEnumerable<(byte[] Key, ulong Seq, byte[] Value)> Table(byte[] data)
    {
        // Footer: metaindex handle, index handle (varints), padding, 8-byte magic.
        int i = data.Length - 48;
        Varint(data, ref i); Varint(data, ref i);
        var indexOffset = (int)Varint(data, ref i);
        var indexSize = (int)Varint(data, ref i);
        foreach (var (_, handle) in Entries(Block(data, indexOffset, indexSize)))
        {
            int j = 0;
            var offset = (int)Varint(handle, ref j);
            var size = (int)Varint(handle, ref j);
            foreach (var (internalKey, value) in Entries(Block(data, offset, size)))
            {
                // Internal key = user key + 8 bytes (sequence << 8 | type). Type 0 is a deletion.
                var tag = BinaryPrimitives.ReadUInt64LittleEndian(internalKey.AsSpan(internalKey.Length - 8));
                yield return (internalKey[..^8], tag >> 8, (tag & 0xFF) == 0 ? [] : value);
            }
        }
    }

    static byte[] Block(byte[] data, int offset, int size)
    {
        var raw = data.AsSpan(offset, size);
        return data[offset + size] switch
        {
            0 => raw.ToArray(),
            1 => Snappy.Decompress(raw),
            var t => throw new InvalidDataException($"Unknown LevelDB block compression {t}"),
        };
    }

    static IEnumerable<(byte[] Key, byte[] Value)> Entries(byte[] block)
    {
        int restarts = (int)BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(block.Length - 4));
        int end = block.Length - 4 - 4 * restarts;
        byte[] key = [];
        for (int i = 0; i < end;)
        {
            int shared = (int)Varint(block, ref i), unshared = (int)Varint(block, ref i), valueLength = (int)Varint(block, ref i);
            key = [.. key.AsSpan(0, shared), .. block.AsSpan(i, unshared)];
            i += unshared;
            yield return (key, block.AsSpan(i, valueLength).ToArray());
            i += valueLength;
        }
    }

    // ---------------------------------------------------------------- write-ahead log (.log)

    static IEnumerable<(byte[] Key, ulong Seq, byte[] Value)> WriteAheadLog(byte[] data)
    {
        const int BlockSize = 32768;
        var record = new List<byte>();
        for (int i = 0; i + 7 <= data.Length;)
        {
            if (BlockSize - i % BlockSize < 7) { i += BlockSize - i % BlockSize; continue; } // trailer padding
            int length = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(i + 4));
            byte type = data[i + 6];
            if (type == 0 || i + 7 + length > data.Length) break;
            var payload = data.AsSpan(i + 7, length);
            i += 7 + length;
            if (type is 1 or 2) record.Clear();      // full / first fragment
            record.AddRange(payload);
            if (type is 1 or 4)                      // full / last fragment: a complete write batch
                foreach (var entry in Batch([.. record])) yield return entry;
        }
    }

    static IEnumerable<(byte[] Key, ulong Seq, byte[] Value)> Batch(byte[] batch)
    {
        ulong seq = BinaryPrimitives.ReadUInt64LittleEndian(batch);
        int count = (int)BinaryPrimitives.ReadUInt32LittleEndian(batch.AsSpan(8));
        int i = 12;
        for (int n = 0; n < count; n++, seq++)
        {
            byte kind = batch[i++];
            int keyLength = (int)Varint(batch, ref i);
            var key = batch.AsSpan(i, keyLength).ToArray();
            i += keyLength;
            if (kind == 1)
            {
                int valueLength = (int)Varint(batch, ref i);
                yield return (key, seq, batch.AsSpan(i, valueLength).ToArray());
                i += valueLength;
            }
            else yield return (key, seq, []);
        }
    }

    static ulong Varint(ReadOnlySpan<byte> data, ref int i)
    {
        ulong result = 0;
        for (int shift = 0; ; shift += 7)
        {
            byte b = data[i++];
            result |= (ulong)(b & 0x7F) << shift;
            if (b < 0x80) return result;
        }
    }

    static ulong Varint(byte[] data, ref int i) => Varint(data.AsSpan(), ref i);
}

/// <summary>Snappy block decompression (the raw format, no framing), as used by LevelDB.</summary>
public static class Snappy
{
    public static byte[] Decompress(ReadOnlySpan<byte> input)
    {
        int i = 0, length = 0;
        for (int shift = 0; ; shift += 7)
        {
            byte b = input[i++];
            length |= (b & 0x7F) << shift;
            if (b < 0x80) break;
        }
        var output = new byte[length];
        int o = 0;
        while (i < input.Length)
        {
            byte tag = input[i++];
            int len, offset;
            switch (tag & 3)
            {
                case 0: // literal
                    len = tag >> 2;
                    if (len >= 60)
                    {
                        int bytes = len - 59;
                        len = 0;
                        for (int b = 0; b < bytes; b++) len |= input[i++] << (8 * b);
                    }
                    len++;
                    input.Slice(i, len).CopyTo(output.AsSpan(o));
                    i += len; o += len;
                    continue;
                case 1: len = ((tag >> 2) & 7) + 4; offset = ((tag >> 5) << 8) | input[i++]; break;
                case 2: len = (tag >> 2) + 1; offset = BinaryPrimitives.ReadUInt16LittleEndian(input[i..]); i += 2; break;
                default: len = (tag >> 2) + 1; offset = (int)BinaryPrimitives.ReadUInt32LittleEndian(input[i..]); i += 4; break;
            }
            if (offset == 0 || offset > o) throw new InvalidDataException("Bad Snappy copy offset");
            for (int k = 0; k < len; k++, o++) output[o] = output[o - offset]; // byte-wise: copies may overlap
        }
        if (o != length) throw new InvalidDataException("Snappy length mismatch");
        return output;
    }
}
