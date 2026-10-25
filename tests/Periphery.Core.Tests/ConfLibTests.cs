using Periphery.Core.Headset;

namespace Periphery.Core.Tests;

public class ConfLibTests
{
    [Fact]
    public void FindDll_ignores_a_copy_next_to_the_exe()
    {
        var planted = Path.Combine(AppContext.BaseDirectory, "osConfLib.dll");
        File.WriteAllBytes(planted, [0x4D, 0x5A]);
        try
        {
            Assert.NotEqual(planted, ConfLib.FindDll());
        }
        finally
        {
            File.Delete(planted);
        }
    }

    [Fact]
    public void ReadTerminated_stops_at_the_first_null() =>
        Assert.Equal("0.920000", ConfLib.ReadTerminated("0.920000\0junk"));

    [Fact]
    public void ReadTerminated_stays_inside_a_buffer_with_no_null()
    {
        var memory = "1234\0".ToCharArray();
        Assert.Equal("12", ConfLib.ReadTerminated(memory.AsSpan(0, 2)));
    }
}
