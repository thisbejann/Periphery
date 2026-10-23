using Periphery.Core.Interop;

namespace Periphery.Core.Tests;

public class AuthenticodeTests
{
    static readonly string DotNetSigned = typeof(object).Assembly.Location;

    [Fact]
    public void Accepts_a_file_signed_by_the_expected_publisher() =>
        Assert.Null(Authenticode.Verify(DotNetSigned, ".NET"));

    [Fact]
    public void Rejects_a_file_signed_by_someone_else() =>
        Assert.Equal("signed by \".NET\", expected \"C-MEDIA ELECTRONICS INC.\"", Authenticode.Verify(DotNetSigned, "C-MEDIA ELECTRONICS INC."));

    [Fact]
    public void Rejects_an_unsigned_file() =>
        Assert.StartsWith("signature not trusted", Authenticode.Verify(typeof(Authenticode).Assembly.Location, "C-MEDIA ELECTRONICS INC."));
}
