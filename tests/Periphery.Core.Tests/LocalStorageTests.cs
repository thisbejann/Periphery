using System.Text;
using Periphery.Core.Interop;
using Periphery.Core.Mouse;

namespace Periphery.Core.Tests;

public class LocalStorageTests
{
    [Fact]
    public void Snappy_expands_literals_and_overlapping_copies()
    {
        // 12 bytes: literal "abcd", then copy 8 bytes from 4 back (overlaps what it writes).
        byte[] compressed = [0x0C, 0x0C, (byte)'a', (byte)'b', (byte)'c', (byte)'d', 0x11, 0x04];

        Assert.Equal("abcdabcdabcd", Encoding.ASCII.GetString(Snappy.Decompress(compressed)));
    }

    [Fact]
    public void Values_decode_by_their_format_tag()
    {
        Assert.Equal("Phantom Orange", ChromiumLocalStorage.DecodeValue([1, .. Encoding.Latin1.GetBytes("Phantom Orange")]));
        Assert.Equal("橙色", ChromiumLocalStorage.DecodeValue([0, .. Encoding.Unicode.GetBytes("橙色")]));
        Assert.Null(ChromiumLocalStorage.DecodeValue([]));
    }

    [Fact]
    public void Latest_write_in_the_log_wins()
    {
        var dir = Directory.CreateTempSubdirectory("periphery-ls-").FullName;
        try
        {
            using (var log = File.Create(Path.Combine(dir, "000004.log")))
            {
                WriteRecord(log, Batch(10, "ATK A9 Air", "Black"));
                WriteRecord(log, Batch(11, "Other Mouse", "White"));
                WriteRecord(log, Batch(12, "ATK A9 Air", "Phantom Orange"));
            }

            Assert.Equal("Phantom Orange", ChromiumLocalStorage.Read(dir, "ATK A9 Air"));
            Assert.Null(ChromiumLocalStorage.Read(dir, "Missing"));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void Unknown_or_missing_skin_falls_back_to_the_first_like_ATK_HUB()
    {
        var skins = AtkMouseSkins.For("ATK A9 Air")!;

        Assert.Equal("Phantom Orange", AtkMouseSkins.Resolve(skins, "Phantom Orange").Name);
        Assert.Equal("Black", AtkMouseSkins.Resolve(skins, null).Name);
        Assert.Equal("Black", AtkMouseSkins.Resolve(skins, "Neon Lime").Name);
    }

    // One LevelDB write batch holding a single Put of a Latin-1 localStorage value for the file:// origin.
    static byte[] Batch(ulong seq, string key, string value)
    {
        var k = Encoding.Latin1.GetBytes($"_file://\0\u0001{key}");
        byte[] v = [1, .. Encoding.Latin1.GetBytes(value)];
        return [.. BitConverter.GetBytes(seq), .. BitConverter.GetBytes(1), 1, (byte)k.Length, .. k, (byte)v.Length, .. v];
    }

    static void WriteRecord(Stream log, byte[] payload)
    {
        log.Write([0, 0, 0, 0]);                                   // CRC (not checked by the reader)
        log.Write(BitConverter.GetBytes((ushort)payload.Length));
        log.WriteByte(1);                                          // full record
        log.Write(payload);
    }
}
