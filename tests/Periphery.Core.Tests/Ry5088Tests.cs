using System.Globalization;
using System.Text.Json;
using Periphery.Core.Keyboard;

namespace Periphery.Core.Tests;

// Replies captured from the Akko 5075 V5 HE TMR through its 8K dongle.
public class Ry5088ProtocolTests
{
    static byte[] Reply(params byte[] head)
    {
        var reply = new byte[Ry5088Protocol.FrameLength];
        head.CopyTo(reply, 0);
        return reply;
    }

    [Theory]
    [InlineData(0x8F, 0x70)]
    [InlineData(0x83, 0x7C)]
    [InlineData(0x87, 0x78)]
    [InlineData(0x91, 0x6E)]
    [InlineData(0x80, 0x7F)]
    public void Frame_carries_the_checksum_the_keyboard_echoes(byte cmd, byte checksum)
    {
        var frame = Ry5088Protocol.Frame(cmd);

        Assert.Equal(64, frame.Length);
        Assert.Equal(cmd, frame[0]);
        Assert.Equal(checksum, frame[7]);
    }

    [Theory]
    [InlineData(0x07)]
    [InlineData(0x03)]
    [InlineData(0x84)]
    public void Frame_refuses_anything_but_the_probe_reads(byte cmd)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Ry5088Protocol.Frame(cmd));
    }

    [Fact]
    public void Status_reads_an_online_keyboard()
    {
        var status = Ry5088Protocol.ParseStatus(Reply(0x00, 0x28, 0x00, 0x00, 0x01, 0x01, 0x01));

        Assert.Equal(new Ry5088DongleStatus(ReplyReady: false, Paired: Ry5088Paired.Keyboard, KeyboardOnline: true, KeyboardBattery: 40, CanSend: true, RfBoot: false), status);
    }

    [Fact]
    public void Status_ignores_keyboard_bytes_when_only_a_mouse_is_paired()
    {
        var status = Ry5088Protocol.ParseStatus(Reply(0x00, 0x28, 0x50, 0x00, 0x00, 0x01, 0x02))!;

        Assert.False(status.KeyboardOnline);
        Assert.Equal(0, status.KeyboardBattery);
    }

    [Fact]
    public void Status_rejects_a_relayed_reply_read_in_its_place()
    {
        Assert.Null(Ry5088Protocol.ParseStatus(Reply(0x87, 0x01, 0x04, 0x00, 0x08, 0xFF, 0x59, 0x00)));
    }

    [Fact]
    public void Rf_version_zero_means_none()
    {
        Assert.Equal((ushort)0, Ry5088Protocol.ParseRfVersion(Reply(0x80, 0, 0, 0, 0, 0, 0, 0x7F)));
    }

    [Fact]
    public void Identity_reads_device_id_and_firmware()
    {
        var identity = Ry5088Protocol.ParseIdentity(Reply(0x8F, 0xD8, 0x0E, 0x00, 0x00, 0x00, 0x00, 0x11, 0x05));

        Assert.Equal(new Ry5088Identity(3800, 0x0511, false), identity);
    }

    [Fact]
    public void Lighting_reads_effect_speed_brightness_mode_and_colour()
    {
        var lighting = Ry5088Protocol.ParseLighting(Reply(0x87, 0x01, 0x04, 0x00, 0x08, 0xFF, 0x59, 0x00));

        Assert.Equal(new Ry5088Lighting(Effect: 1, Speed: 0, Brightness: 0, Option: 0, ColorMode: 8, Rgb: (0xFF, 0x59, 0x00)), lighting);
        Assert.Equal("Always on", lighting!.EffectName);
        Assert.Equal("#FF5900", lighting.ShownColor);
    }

    [Theory]
    [InlineData(0x07, 0xFF, 0x59, 0x00, "rainbow")]
    [InlineData(0x03, 0x12, 0x34, 0x56, "preset #FF5500")]
    [InlineData(0x08, 0xFA, 0xFF, 0xFA, "#FFFFFF")]
    public void Shown_color_follows_the_color_mode(byte mode, byte r, byte g, byte b, string shown)
    {
        var lighting = Ry5088Protocol.ParseLighting(Reply(0x87, 0x02, 0x02, 0x03, mode, r, g, b))!;

        Assert.Equal(shown, lighting.ShownColor);
    }

    [Fact]
    public void Lighting_write_is_the_read_block_with_the_write_command_and_its_own_checksum()
    {
        var read = Reply(0x87, 0x04, 0x01, 0x03, 0x28, 0xFF, 0x59, 0x00);

        var frame = Ry5088Protocol.LightingFrame(Ry5088Protocol.ParseLighting(read)!);

        // 0xFF - ((07+04+01+03+28+FF+59+00) & 0xFF)
        Assert.Equal([0x07, 0x04, 0x01, 0x03, 0x28, 0xFF, 0x59, 0x00, 0x70], frame[..9]);
        Assert.Equal(64, frame.Length);
        Assert.All(frame[9..], b => Assert.Equal(0, b));
    }

    [Theory]
    [InlineData(26, 0, 0, 0, 8)]
    [InlineData(1, 5, 0, 0, 8)]
    [InlineData(1, -1, 0, 0, 8)]
    [InlineData(1, 0, 5, 0, 8)]
    [InlineData(1, 0, 0, 16, 8)]
    [InlineData(1, 0, 0, 0, 9)]
    public void Lighting_write_refuses_values_the_keyboard_does_not_have(byte effect, int speed, int brightness, byte option, byte mode)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Ry5088Protocol.LightingFrame(new(effect, speed, brightness, option, mode, (0, 0, 0))));
    }

    [Fact]
    public void Polling_reads_8000_Hz()
    {
        Assert.Equal(8000, Ry5088Protocol.ParsePollingHz(Reply(0x83, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x7C)));
    }

    [Fact]
    public void Polling_is_null_for_an_unknown_code()
    {
        Assert.Null(Ry5088Protocol.ParsePollingHz(Reply(0x83, 0x00, 0x07)));
    }

    [Fact]
    public void Sleep_reads_seconds()
    {
        var sleep = Ry5088Protocol.ParseSleep(Reply(0x91, 0, 0, 0, 0, 0, 0, 0x6E, 0x78, 0x00, 0x78, 0x00, 0x0C, 0x03, 0x0C, 0x03));

        Assert.Equal(new Ry5088Sleep(120, 120, 780, 780), sleep);
    }

    [Theory]
    [InlineData(8000, 0, 0xFC)]
    [InlineData(1000, 3, 0xF9)]
    [InlineData(125, 6, 0xF6)]
    public void Polling_write_carries_the_code_and_checksum(int hz, byte code, byte checksum)
    {
        Assert.Equal([0x03, 0, code, 0, 0, 0, 0, checksum], Ry5088Protocol.PollingFrame(hz)[..8]);
    }

    [Fact]
    public void Polling_write_refuses_a_rate_without_a_code()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Ry5088Protocol.PollingFrame(3000));
    }

    [Fact]
    public void Sleep_write_sends_all_four_times_where_the_read_has_them()
    {
        var frame = Ry5088Protocol.SleepFrame(new(120, 600, 780, 900));

        Assert.Equal([0x11, 0, 0, 0, 0, 0, 0, 0xEE, 0x78, 0x00, 0x58, 0x02, 0x0C, 0x03, 0x84, 0x03], frame[..16]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(59)]
    [InlineData(3601)]
    public void Sleep_write_refuses_times_akko_cloud_would_not_set(int seconds)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Ry5088Protocol.SleepFrame(new(120, seconds, 780, 780)));
    }

    [Fact]
    public void Replies_to_another_command_are_rejected()
    {
        var lighting = Reply(0x87, 0x01, 0x04, 0x00, 0x08, 0xFF, 0x59, 0x00);

        Assert.Null(Ry5088Protocol.ParseIdentity(lighting));
        Assert.Null(Ry5088Protocol.ParsePollingHz(lighting));
        Assert.Null(Ry5088Protocol.ParseSleep(lighting));
        Assert.Null(Ry5088Protocol.ParseLighting(Reply(0x8F, 0xD8, 0x0E)));
    }
}

public class AkkoModelCatalogTests
{
    [Fact]
    public void Finds_the_5075_V5_HE_TMR()
    {
        Assert.Equal(new AkkoModel("ry5088_akko_5075_us_tmr_3m_8k_8k_ry1049es", "5075 V5 HE TMR"), AkkoModelCatalog.Find(3800));
    }

    [Fact]
    public void Resolves_every_entry_in_akko_models_json()
    {
        using var stream = typeof(AkkoModelCatalog).Assembly.GetManifestResourceStream("Periphery.Core.akko_models.json")!;
        using var doc = JsonDocument.Parse(stream);

        var entries = doc.RootElement.EnumerateObject().ToList();
        Assert.Equal(504, entries.Count);
        foreach (var entry in entries)
        {
            var expected = new AkkoModel(entry.Value.GetProperty("name").GetString()!, entry.Value.GetProperty("displayName").GetString());
            Assert.Equal(expected, AkkoModelCatalog.Find(uint.Parse(entry.Name, CultureInfo.InvariantCulture)));
        }
    }

    [Fact]
    public void Returns_null_for_an_unknown_id()
    {
        Assert.Null(AkkoModelCatalog.Find(0xFFFFFFFF));
    }
}
