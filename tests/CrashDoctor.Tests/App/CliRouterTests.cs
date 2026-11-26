using CrashDoctor.App.Cli;
using Xunit;

namespace CrashDoctor.Tests.App;

public sealed class CliRouterTests
{
    [Fact]
    public void Parse_ScanWithMultipleExportFormats_ReturnsValidCommand()
    {
        var parsed = CliOptions.Parse(["scan", "--export", "html,json,md", "--out", @"C:\temp\laudo", "--days", "7"]);

        Assert.True(parsed.IsValid);
        Assert.Equal(CliCommand.Scan, parsed.Command);
        Assert.Equal(["html", "json", "md"], parsed.ExportFormats);
        Assert.Equal(@"C:\temp\laudo", parsed.OutputDirectory);
        Assert.Equal(7, parsed.DaysBack);
        Assert.False(parsed.AllowOnlineSymbols);
    }

    [Fact]
    public void Parse_ScanWithPdbOnline_SetsAllowOnlineSymbolsTrue()
    {
        var parsed = CliOptions.Parse(["scan", "--pdb-online"]);

        Assert.True(parsed.IsValid);
        Assert.Equal(CliCommand.Scan, parsed.Command);
        Assert.True(parsed.AllowOnlineSymbols);
    }

    [Fact]
    public void Parse_ImportHwinfoCsv_ExtractsPath()
    {
        var parsed = CliOptions.Parse(["import-hwinfo", @"E:\logs\sensor.csv"]);

        Assert.True(parsed.IsValid);
        Assert.Equal(CliCommand.ImportHWiNFO, parsed.Command);
        Assert.Equal(@"E:\logs\sensor.csv", parsed.InputFile);
    }

    [Fact]
    public void Parse_RecorderStatus_ExtractsRecorderAction()
    {
        var parsed = CliOptions.Parse(["recorder", "status"]);

        Assert.True(parsed.IsValid);
        Assert.Equal(CliCommand.Recorder, parsed.Command);
        Assert.Equal("status", parsed.RecorderAction);
    }

    [Fact]
    public void Parse_HelpAndInvalidArgs_HandledExplicitly()
    {
        var help = CliOptions.Parse(["--help"]);
        var invalid = CliOptions.Parse(["unknown-command"]);

        Assert.True(help.IsValid);
        Assert.Equal(CliCommand.Help, help.Command);
        Assert.False(invalid.IsValid);
    }
}
