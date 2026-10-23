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
}
