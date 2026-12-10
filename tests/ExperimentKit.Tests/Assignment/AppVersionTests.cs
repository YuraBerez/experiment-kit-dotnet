namespace ExperimentKit.Tests.Assignment;

public class AppVersionTests
{
    [Theory]
    [InlineData("2", "2.0.0.0")]
    [InlineData("2.1", "2.1.0")]
    [InlineData("2.1.0-beta", "2.1")]
    [InlineData("2.1.0+build.5", "2.1.0.0")]
    [InlineData("10.0.1.7", "10.0.1.7")]
    public void Equal_versions(string left, string right)
    {
        Assert.True(AppVersion.TryParse(left, out var a));
        Assert.True(AppVersion.TryParse(right, out var b));
        Assert.Equal(0, a.CompareTo(b));
    }

    [Theory]
    [InlineData("2.2.9", "2.3")]
    [InlineData("2.9", "2.10")]
    [InlineData("1.9.9.9", "2")]
    public void Lower_versions(string lower, string higher)
    {
        Assert.True(AppVersion.TryParse(lower, out var a));
        Assert.True(AppVersion.TryParse(higher, out var b));
        Assert.True(a.CompareTo(b) < 0);
        Assert.True(b.CompareTo(a) > 0);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("latest")]
    [InlineData("x.y")]
    [InlineData("2.")]
    [InlineData(".2")]
    [InlineData("1.2.3.4.5")]
    [InlineData("-beta")]
    [InlineData(" 2.0")]
    [InlineData("2.-1")]
    [InlineData("99999999999")]
    public void Invalid_versions(string? value)
    {
        Assert.False(AppVersion.TryParse(value, out _));
    }
}
