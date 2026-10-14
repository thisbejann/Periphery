using Periphery.Core.Headset;

namespace Periphery.Core.Tests;

public class McHoseDongleTests
{
    static byte[] Reply(byte level, byte state)
    {
        var reply = new byte[64];
        reply[0] = McHoseDongle.ReportId;
        reply[1] = 0x65;
        reply[2] = level;
        reply[3] = state;
        return reply;
    }

    [Fact]
    public void Reads_level_and_state()
    {
        // Captured from a V9 PRO on battery: 55-65-5A-02.
        Assert.Equal(new HeadsetBattery(HeadsetPower.OnBattery, 90), McHoseDongle.ParseBattery(Reply(0x5A, 2)));
        Assert.Equal(new HeadsetBattery(HeadsetPower.Charging, 41), McHoseDongle.ParseBattery(Reply(41, 3)));
        Assert.Equal(new HeadsetBattery(HeadsetPower.Charged, 100), McHoseDongle.ParseBattery(Reply(100, 4)));
    }

    [Fact]
    public void Asleep_state_means_off_with_no_level()
    {
        var battery = McHoseDongle.ParseBattery(Reply(55, 26));
        Assert.False(battery.IsOn);
        Assert.Null(battery.Percent);
    }

    [Fact]
    public void Unknown_state_is_on_battery_and_level_is_clamped()
    {
        Assert.Equal(new HeadsetBattery(HeadsetPower.OnBattery, 100), McHoseDongle.ParseBattery(Reply(200, 9)));
    }

    [Fact]
    public void Rejects_other_reports()
    {
        Assert.Throws<ArgumentException>(() => McHoseDongle.ParseBattery([0x55, 0x66, 1, 2]));
        Assert.Throws<ArgumentException>(() => McHoseDongle.ParseBattery([0x55, 0x65]));
    }
}
