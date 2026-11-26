using System;
using System.IO;
using Xunit;

namespace CrashDoctor.Tests.Security;

public sealed class AntiCheatComplianceTests
{
    private static readonly string[] ForbiddenTokens =
    [
        "OpenProcess(",
        "WriteProcessMemory(",
        "ReadProcessMemory(",
        "SetWindowsHookEx(",
        "CreateService(",
        "WinRing0.sys",
        "PawnIO.sys"
    ];

    [Fact]
    public void SourceCode_MustNotContainForbiddenKernelOrProcessInjectionApis()
    {
        var repoRoot = FindRepoRoot();
        var srcDir = Path.Combine(repoRoot, "src");
        var csFiles = Directory.GetFiles(srcDir, "*.cs", SearchOption.AllDirectories);

        foreach (var file in csFiles)
        {
            var content = File.ReadAllText(file);
            foreach (var token in ForbiddenTokens)
            {
                Assert.False(
                    content.Contains(token, StringComparison.Ordinal),
                    $"Token proibido '{token}' encontrado em '{file}'. Viola a politica 100% User-Mode / Anti-Cheat.");
            }
        }
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CrashDoctor.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("CrashDoctor.sln nao encontrado.");
    }
}
