using TS3PackageFusion;
using Xunit;

namespace TS3PackageFusion.Tests;

public sealed class AppUpdateCheckerTests
{
    [Theory]
    [InlineData("v1.2.2", true)]
    [InlineData("1.3.0", true)]
    [InlineData("v1.2.1", false)]
    [InlineData("v1.1.9", false)]
    [InlineData("v1.2.1-beta", false)]
    [InlineData("invalid", false)]
    public void Compares_release_versions(string tag, bool expected) =>
        Assert.Equal(expected, AppUpdateChecker.IsNewer(tag, new Version(1, 2, 1, 0)));
}
