using System.Runtime.CompilerServices;

namespace Periphery.Core.Tests;

static class TestDataDir
{
    [ModuleInitializer]
    internal static void KeepTestsOutOfTheRealLog() =>
        Environment.SetEnvironmentVariable("PERIPHERY_DATA_DIR", Path.Combine(Path.GetTempPath(), "Periphery.Tests"));
}
