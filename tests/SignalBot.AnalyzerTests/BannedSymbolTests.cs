using FluentAssertions;
using System.Diagnostics;
using Xunit;

namespace SignalBot.AnalyzerTests;

public sealed class BannedSymbolTests
{
    // Navigate up from bin/Debug/net8.0 → SignalBot.AnalyzerTests → tests → repo root
    private static readonly string RepoRoot =
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    private static readonly string BadLogicProjectPath =
        Path.Combine(RepoRoot, "tests", "SignalBot.AnalyzerTests", "Fixtures", "BadLogicProject");

    [Fact]
    public void BadLogicProject_FailsToBuildDueToRS0030()
    {
        Directory.Exists(BadLogicProjectPath).Should().BeTrue(
            $"fixture should exist at {BadLogicProjectPath}");

        var result = RunDotnetBuild(BadLogicProjectPath);

        result.ExitCode.Should().NotBe(0,
            "RS0030 (BannedApiAnalyzer) should cause a build failure for banned DateTime.UtcNow usage");

        result.Output.Should().ContainAny("RS0030", "BAN0001", "error",
            "the build output should contain a banned-api diagnostic code or error");
    }

    [Fact]
    public void BannedSymbolsFile_ContainsDateTimeUtcNow()
    {
        var txtPath = Path.Combine(RepoRoot, "build", "BannedSymbols.txt");
        File.Exists(txtPath).Should().BeTrue("BannedSymbols.txt must exist in build/");

        var content = File.ReadAllText(txtPath);
        content.Should().Contain("System.DateTime.UtcNow",
            "DateTime.UtcNow must be banned to enforce IClock usage");
        content.Should().Contain("System.DateTime.Now",
            "DateTime.Now must be banned");
        content.Should().Contain("System.Diagnostics.Stopwatch",
            "Stopwatch must be banned");
    }

    private static (int ExitCode, string Output) RunDotnetBuild(string projectDir)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "dotnet",
            Arguments = "build --no-incremental -v quiet",
            WorkingDirectory = projectDir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };

        using var proc = Process.Start(psi)!;
        var stdout = proc.StandardOutput.ReadToEnd();
        var stderr = proc.StandardError.ReadToEnd();
        proc.WaitForExit(60_000);

        return (proc.ExitCode, stdout + "\n" + stderr);
    }
}
