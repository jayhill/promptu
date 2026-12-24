using System.Reflection;

namespace ZachJohnson.Promptu.Tests;

public class AppVersionTests
{
    [Theory]
    [InlineData("1.0.0", ReleaseType.Release)]
    [InlineData("1.0.0+build-2", ReleaseType.Release)]
    [InlineData("1.1.0-alpha.1", ReleaseType.Alpha)]
    [InlineData("1.1.0-beta.2", ReleaseType.Beta)]
    [InlineData("1.1.0-rc.1", ReleaseType.Preview)]
    [InlineData("1.1.0-preview.3", ReleaseType.Preview)]
    public void ChannelFollowsThePrereleaseIdentifier(string version, ReleaseType channel) =>
        Assert.Equal(channel, AppVersion.Channel(version));

    [Fact]
    public void PublicAndNumericVersionsComeFromTheSameVersion()
    {
        var assembly = typeof(AppVersion).Assembly;
        string numeric = AppVersion.Display.Split('-', '+')[0] + ".0";
        Assert.Equal(numeric, assembly.GetName().Version.ToString());
        Assert.Equal(numeric, assembly.GetCustomAttribute<AssemblyFileVersionAttribute>().Version);
        Assert.StartsWith("Promptu/" + AppVersion.Display, Updater.DefaultUserAgent);
        Assert.StartsWith("Promptu/" + AppVersion.Display, Updater.FaviconUserAgent);
    }
}
