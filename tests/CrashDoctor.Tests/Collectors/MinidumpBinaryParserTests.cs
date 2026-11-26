using System.Text;
using CrashDoctor.Collectors.Dumps;
using Xunit;

namespace CrashDoctor.Tests.Collectors;

public sealed class MinidumpBinaryParserTests
{
    [Fact]
    public void ParseStream_Pagedu64KernelDump_ExtractsBugCheckCodeAndParameters()
    {
        var buffer = new byte[0x2000];
        Encoding.ASCII.GetBytes("PAGEDU64").CopyTo(buffer, 0);
        BitConverter.GetBytes(0x00000116u).CopyTo(buffer, 0x38); // VIDEO_TDR_FAILURE
        BitConverter.GetBytes(0xFFFFAA0011223344UL).CopyTo(buffer, 0x40);
        BitConverter.GetBytes(0x0000000000000004UL).CopyTo(buffer, 0xF88); // Small dump
        Encoding.ASCII.GetBytes(@"C:\Windows\System32\DriverStore\nvlddmkm.sys").CopyTo(buffer, 0x1100);

        using var ms = new MemoryStream(buffer);
        var info = MinidumpBinaryParser.Parse(ms, "112626-10000-01.dmp", DateTimeOffset.UtcNow);

        Assert.NotNull(info);
        Assert.Equal("PAGEDU64", info!.Signature);
        Assert.Equal(0x116u, info.BugCheckCode);
        Assert.Equal("VIDEO_TDR_FAILURE", info.BugCheckName);
        Assert.Equal(0xFFFFAA0011223344UL, info.Parameter1);
        Assert.Contains("nvlddmkm.sys", info.SuspectDrivers);
    }

    [Fact]
    public void ParseStream_MdmpLiveKernelDump_ExtractsSignatureAndDrivers()
    {
        var buffer = new byte[256];
        Encoding.ASCII.GetBytes("MDMP").CopyTo(buffer, 0);
        BitConverter.GetBytes(0xA793u).CopyTo(buffer, 4);
        Encoding.Unicode.GetBytes("amdkmdag.sys").CopyTo(buffer, 64);

        using var ms = new MemoryStream(buffer);
        var info = MinidumpBinaryParser.Parse(ms, "WATCHDOG-2026.dmp", DateTimeOffset.UtcNow);

        Assert.NotNull(info);
        Assert.Equal("MDMP", info!.Signature);
        Assert.Contains("amdkmdag.sys", info.SuspectDrivers);
    }

    [Fact]
    public void ParseStream_InvalidHeader_ReturnsNull()
    {
        var buffer = Encoding.ASCII.GetBytes("INVALID_DUMP_HEADER_DATA");
        using var ms = new MemoryStream(buffer);
        var info = MinidumpBinaryParser.Parse(ms, "bad.dmp", DateTimeOffset.UtcNow);
        Assert.Null(info);
    }
}
