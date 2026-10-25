using System.Text.Json;
using Periphery.Core.Keyboard;
using Periphery.Core.Mouse;

namespace Periphery.Core.Tests;

public class CompxProtocolTests
{
    // Checksums observed in packets the real 8K dongle accepted and answered.
    [Theory]
    [InlineData(CompxProtocol.Command.GetBattery, 0, 0, 0x49)]
    [InlineData(CompxProtocol.Command.GetWirelessOnline, 0, 0, 0x4A)]
    [InlineData(CompxProtocol.Command.GetMouseVersion, 0, 0, 0x3B)]
    [InlineData(CompxProtocol.Command.GetEeprom, 0, 6, 0x3F)]
    [InlineData(CompxProtocol.Command.GetEeprom, 12, 8, 0x31)]
    public void Build_matches_observed_checksums(byte command, ushort address, byte length, byte checksum)
    {
        var report = CompxProtocol.Build(command, address, length);

        Assert.Equal(17, report.Length);
        Assert.Equal(8, report[0]);
        Assert.Equal(checksum, report[16]);
    }

    [Fact]
    public void Observed_dongle_reply_has_valid_checksum()
    {
        byte[] reply = [0x08, 0x08, 0x00, 0x00, 0x00, 0x06, 0x01, 0x54, 0x04, 0x51, 0x02, 0x53, 0, 0, 0, 0, 0x40];

        Assert.Equal(reply[16], CompxProtocol.Check(reply.Take(16).Sum(b => b)));
    }

    [Fact]
    public void Paired_write_appends_check_bytes()
    {
        var report = CompxProtocol.BuildPairedWrite(CompxProtocol.Address.ReportRate, 1, 4, 2);

        Assert.Equal(CompxProtocol.Command.SetEeprom, report[1]);
        Assert.Equal(6, report[5]);
        Assert.Equal(new byte[] { 0x01, 0x54, 0x04, 0x51, 0x02, 0x53 }, report[6..12]);
    }

    [Fact]
    public void Reply_matching_requires_same_eeprom_address()
    {
        var request = CompxProtocol.Build(CompxProtocol.Command.GetEeprom, 12, 8);
        var other = CompxProtocol.Build(CompxProtocol.Command.GetEeprom, 20, 8);

        Assert.True(CompxProtocol.IsReplyTo(request, request));
        Assert.False(CompxProtocol.IsReplyTo(other, request));
    }

    [Theory]
    [InlineData(1000, 1)]
    [InlineData(8000, 64)]
    [InlineData(125, 8)]
    public void Polling_rate_codes_round_trip(int hz, byte code)
    {
        Assert.Equal(code, CompxProtocol.HzToRateCode(hz));
        Assert.Equal(hz, CompxProtocol.RateCodeToHz[code]);
    }
}

public class CompxDpiTests
{
    [Theory]
    [InlineData(MouseSensor.PAW3950Ultra, 800, 79, 0)]
    [InlineData(MouseSensor.PAW3950Ultra, 10000, 0xE7, 0x0C | 0xC0)]
    [InlineData(MouseSensor.PAW3950Ultra, 26000, 63, (1 << 2) | 2 | (1 << 6) | 32)]
    [InlineData(MouseSensor.PAW3395, 1600, 31, 0)]
    public void Encode_produces_expected_bytes(MouseSensor sensor, int dpi, byte low, byte ex)
    {
        var raw = CompxDpi.Encode(sensor, dpi);

        Assert.Equal(low, raw.X);
        Assert.Equal(low, raw.Y);
        Assert.Equal(ex, raw.Ex);
    }

    [Theory]
    [InlineData(MouseSensor.PAW3950Ultra)]
    [InlineData(MouseSensor.PAW3950)]
    [InlineData(MouseSensor.PAW3395)]
    public void Decode_inverts_encode_across_range(MouseSensor sensor)
    {
        var (min, max) = CompxDpi.Range(sensor);
        for (int dpi = min; dpi <= max; dpi += 37)
        {
            var snapped = CompxDpi.Snap(sensor, dpi);
            var decoded = CompxDpi.Decode(sensor, CompxDpi.Encode(sensor, dpi));
            Assert.Equal((snapped, snapped), decoded);
        }
    }

    [Fact]
    public void Ultra_snaps_into_representable_steps()
    {
        Assert.Equal(10050, CompxDpi.Snap(MouseSensor.PAW3950Ultra, 10010));
        Assert.Equal(42000, CompxDpi.Snap(MouseSensor.PAW3950Ultra, 99999));
        Assert.Equal(31000, CompxDpi.Snap(MouseSensor.PAW3950Ultra, 30990));
    }

    [Fact]
    public void Catalog_knows_the_A9_Air()
    {
        Assert.Equal(new AtkMouseModel("ATK A9 Air", MouseSensor.PAW3950Ultra), AtkMouseCatalog.Find(1, 21));
    }

    [Fact]
    public void Catalog_resolves_every_entry_in_atk_mice_json()
    {
        using var stream = typeof(AtkMouseCatalog).Assembly.GetManifestResourceStream("Periphery.Core.atk_mice.json")!;
        using var doc = JsonDocument.Parse(stream);

        var entries = doc.RootElement.EnumerateObject().ToList();
        Assert.Equal(103, entries.Count);
        foreach (var entry in entries)
        {
            var ids = entry.Name.Split(',').Select(byte.Parse).ToArray();
            var expected = new AtkMouseModel(
                entry.Value.GetProperty("name").GetString()!,
                Enum.Parse<MouseSensor>(entry.Value.GetProperty("sensor").GetString()!));
            Assert.Equal(expected, AtkMouseCatalog.Find(ids[0], ids[1]));
        }
    }

    [Fact]
    public void Catalog_returns_null_for_an_unknown_mouse()
    {
        Assert.Null(AtkMouseCatalog.Find(0, 0));
    }
}

public class CompxLiftOffTests
{
    [Fact]
    public void PAW3950_Ultra_offers_every_level_of_ATK_HUBs_slider()
    {
        var levels = CompxLiftOff.Levels(MouseSensor.PAW3950Ultra);

        Assert.Equal(Enumerable.Range(1, 11).Select(n => (byte)n), levels.Select(l => l.Value));
        Assert.Equal("0.7 mm", levels[0].Label);
        Assert.Equal("1.0 mm", levels.Single(l => l.Value == 4).Label);
        Assert.Equal("1.7 mm", levels[^1].Label);
    }

    [Fact]
    public void PAW3950_adds_0_7_mm_to_the_1_and_2_mm_levels()
    {
        Assert.Equal([(3, "0.7 mm"), (1, "1 mm"), (2, "2 mm")], CompxLiftOff.Levels(MouseSensor.PAW3950));
    }

    [Fact]
    public void Other_sensors_offer_1_and_2_mm()
    {
        Assert.Equal([(1, "1 mm"), (2, "2 mm")], CompxLiftOff.Levels(MouseSensor.PAW3395));
    }
}

public class KeyboardCatalogTests
{
    [Fact]
    public void Names_the_FEKER_IK75_from_its_generic_product_string()
    {
        Assert.Equal("FEKER IK75", KeyboardCatalog.Find(0x320F, 0x5055, "RGB Keyboard"));
    }

    [Fact]
    public void Leaves_other_boards_on_the_shared_product_id_alone()
    {
        Assert.Null(KeyboardCatalog.Find(0x320F, 0x5055, "ATK V75X"));
        Assert.Null(KeyboardCatalog.Find(0x320F, 0x5055, null));
    }
}

public class EvisionProtocolTests
{
    [Fact]
    public void Build_lays_out_header_like_the_vendor_tool()
    {
        var report = EvisionProtocol.Build(0x0102, EvisionProtocol.Command.GetKeyboardFunction, 56, 0);

        Assert.Equal(64, report.Length);
        Assert.Equal(new byte[] { 4, 0x02, 0x01, 5, 56, 0, 0, 0 }, report[..8]);
    }

    [Fact]
    public void Error_and_matching_follow_request_code()
    {
        var request = EvisionProtocol.Build(7, EvisionProtocol.Command.GetKeyboardFunction, 56, 0);
        var reply = (byte[])request.Clone();
        reply[3] = 0xFF;

        Assert.True(EvisionProtocol.IsReplyTo(reply, request));
        Assert.True(EvisionProtocol.IsError(reply));
    }

    [Fact]
    public void Config_write_preserves_unknown_bytes_and_clears_byte_44()
    {
        var bytes = Enumerable.Range(0, 56).Select(i => (byte)(i + 1)).ToArray();
        var config = new EvisionConfig(bytes) { [EvisionConfig.Brightness] = 0 };

        var data = config.ToWriteData();

        Assert.Equal(0, data[EvisionConfig.Brightness]);
        Assert.Equal(0, data[44]);
        Assert.Equal(bytes[43], data[43]);
        Assert.Equal(bytes[45], data[45]);
    }
}
