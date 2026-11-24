using Cellini.Core.Logging;

namespace Cellini.Core.Tests.Logging;

public sealed class LoggingCommandLineTests
{
    [Fact]
    public void ReadConfiguration_DefaultsToInformation()
    {
        var configuration = LoggingCommandLine.ReadConfiguration([], null, out var errors);

        Assert.Empty(errors);
        Assert.Equal("Information", configuration["LogLevel:Default"]);
    }

    [Fact]
    public void ReadConfiguration_LogLevelOption_SetsDefaultLevel()
    {
        var configuration = LoggingCommandLine.ReadConfiguration(["--session", ":temp", "--log-level", "debug"], null, out var errors);

        Assert.Empty(errors);
        Assert.Equal("debug", configuration["LogLevel:Default"]);
    }

    [Fact]
    public void ReadConfiguration_LoggingKeys_SetCategoryLevels()
    {
        var configuration = LoggingCommandLine.ReadConfiguration(
            ["--Logging:LogLevel:Cellini.GUILib.Sessions=Trace", "--ignore-window-placement", "--Logging:LogLevel:Avalonia", "Error"],
            new Dictionary<string, string?> { ["LogLevel:Avalonia"] = "Warning" },
            out var errors);

        Assert.Empty(errors);
        Assert.Equal("Trace", configuration["LogLevel:Cellini.GUILib.Sessions"]);
        Assert.Equal("Error", configuration["LogLevel:Avalonia"]);
    }

    [Fact]
    public void ReadConfiguration_DefaultValues_ApplyWithoutOptions()
    {
        var configuration = LoggingCommandLine.ReadConfiguration([], new Dictionary<string, string?> { ["LogLevel:Avalonia"] = "Warning" }, out _);

        Assert.Equal("Warning", configuration["LogLevel:Avalonia"]);
    }

    [Theory]
    [InlineData("--log-level", "loud")]
    [InlineData("--log-level", "3")]
    [InlineData("--Logging:LogLevel:Default=verbose")]
    [InlineData("--log-level")]
    [InlineData("--Logging:=Debug")]
    public void ReadConfiguration_InvalidOption_IsSkippedWithError(params string[] args)
    {
        var configuration = LoggingCommandLine.ReadConfiguration(args, null, out var errors);

        Assert.Single(errors);
        Assert.Equal("Information", configuration["LogLevel:Default"]);
    }
}
