using Cellini.Core.Development;

namespace Cellini.Core.Tests.Development;

public sealed class DevelopmentOptionsTests
{
    [Theory]
    [InlineData("1500ms", 1500, 1500)]
    [InlineData("2s", 2000, 2000)]
    [InlineData("0.5s", 500, 500)]
    [InlineData("250", 250, 250)]
    [InlineData("500ms-3s", 500, 3000)]
    public void TryParse_ReadsDurationsAndRanges(string text, double shortestMilliseconds, double longestMilliseconds)
    {
        Assert.True(MinimumDiscoveryTime.TryParse(text, out var time, out var error), error);
        Assert.Equal(TimeSpan.FromMilliseconds(shortestMilliseconds), time.Shortest);
        Assert.Equal(TimeSpan.FromMilliseconds(longestMilliseconds), time.Longest);
    }

    [Theory]
    [InlineData("")]
    [InlineData("fast")]
    [InlineData("-1s")]
    [InlineData("3s-1s")]
    [InlineData("1s-2s-3s")]
    public void TryParse_RejectsInvalidText(string text)
    {
        Assert.False(MinimumDiscoveryTime.TryParse(text, out _, out var error));
        Assert.NotEmpty(error);
    }

    [Fact]
    public void DevelopmentOptions_ReadsMinimumDiscoveryTimeAndSkipsOtherArguments()
    {
        var options = DevelopmentOptions.Parse(["--session", ":temp", "--dev-min-discovery-time", "1s"], out var errors);

        Assert.Empty(errors);
        Assert.Equal(new MinimumDiscoveryTime(TimeSpan.FromSeconds(1)), options.MinimumDiscoveryTime);
    }

    [Fact]
    public void DevelopmentOptions_ReportsMissingValue()
    {
        var options = DevelopmentOptions.Parse(["--dev-min-discovery-time"], out var errors);

        Assert.Single(errors);
        Assert.Null(options.MinimumDiscoveryTime);
    }
}
