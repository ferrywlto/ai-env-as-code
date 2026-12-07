namespace Aec.Tests;

[Collection(ProcessStateTestGroup.Name)]
public sealed class EnrolledApplyTests
{
    [Fact]
    public void AppliesBothTargetsAndCodexConfigThenReportsUnchanged()
    {
        using var layout = new MigrationPortableCapturePreviewTests.Layout("codex", "copilot");
        var codexTarget = File.ReadAllBytes(layout.Runtime("codex"));
        var copilotTarget = File.ReadAllBytes(layout.Runtime("copilot"));
        var commit = layout.Files.Head();
        layout.EditRuntime("codex", "Shared approval.", "Codex runtime edit.");
        layout.EditRuntime("copilot", "Shared approval.", "Copilot runtime edit.");
        File.WriteAllText(layout.ConfigRuntime, "personality = \"pragmatic\"\nmodel = \"keep-me\"\n");

        var result = TestApplication.Run("apply", "--repo", layout.Repository);

        Assert.Equal(0, result.ExitCode);
        Assert.Empty(result.Error);
        Assert.Equal(Lines("codex: applied", "copilot: applied"), result.Output);
        Assert.Equal(codexTarget, File.ReadAllBytes(layout.Runtime("codex")));
        Assert.Equal(copilotTarget, File.ReadAllBytes(layout.Runtime("copilot")));
        Assert.Equal("personality = \"friendly\"\nmodel = \"keep-me\"\n", File.ReadAllText(layout.ConfigRuntime));
        Assert.Equal(commit, layout.Files.Head());
        Assert.Empty(layout.Files.Git("status", "--porcelain"));

        layout.Files.AssertNoChanges(() =>
        {
            var repeat = TestApplication.Run("apply", "--repo", layout.Repository);
            Assert.Equal(0, repeat.ExitCode);
            Assert.Empty(repeat.Error);
            Assert.Equal(Lines("codex: unchanged", "copilot: unchanged"), repeat.Output);
        });
    }

    [Theory]
    [InlineData(true, "codex: unchanged")]
    [InlineData(false, "codex: skipped (not enrolled)")]
    public void ReportsSkippedProviders(bool keepCodex, string expectedCodex)
    {
        using var layout = new MigrationPortableCapturePreviewTests.Layout("codex", "copilot");
        File.WriteAllText(layout.Runtime("copilot"), "Unmanaged Copilot instructions.\n");
        if (!keepCodex)
        {
            File.Delete(layout.Runtime("codex"));
        }

        layout.Files.AssertNoChanges(() =>
        {
            var result = TestApplication.Run("apply", "--repo", layout.Repository);

            Assert.Equal(0, result.ExitCode);
            Assert.Empty(result.Error);
            Assert.Equal(Lines(expectedCodex, "copilot: skipped (not enrolled)"), result.Output);
        });
    }

    [Fact]
    public void ReportsCompletedCodexWhenCopilotChangesAfterPreflight()
    {
        using var layout = new MigrationPortableCapturePreviewTests.Layout("codex", "copilot");
        var codexTarget = File.ReadAllBytes(layout.Runtime("codex"));
        layout.EditRuntime("codex", "Shared approval.", "Codex runtime edit.");
        const string externalEdit = "Copilot changed after preflight.";
        using var output = new ObservedOutput(line =>
        {
            if (line == "codex: applied")
            {
                layout.EditRuntime("copilot", "Shared approval.", externalEdit);
            }
        });
        using var error = new StringWriter();

        var exitCode = AecApplication.Run(["apply", "--repo", layout.Repository], output, error);

        Assert.Equal(1, exitCode);
        Assert.Equal(Lines("codex: applied"), output.ToString());
        Assert.Contains("copilot apply failed", error.ToString(), StringComparison.Ordinal);
        Assert.Contains("changed after preflight", error.ToString(), StringComparison.Ordinal);
        Assert.Equal(codexTarget, File.ReadAllBytes(layout.Runtime("codex")));
        Assert.Contains(externalEdit, File.ReadAllText(layout.Runtime("copilot")), StringComparison.Ordinal);
    }

    [Fact]
    public void GuidedInitReportsFailureWhenAutomaticApplyCannotFinish()
    {
        using var layout = new MigrationPortableCapturePreviewTests.Layout("codex", "copilot");
        const string externalEdit = "Copilot changed after preflight.";
        using var output = new ObservedOutput(line =>
        {
            if (line == "codex: unchanged")
            {
                layout.EditRuntime("copilot", "Shared approval.", externalEdit);
            }
        });
        using var error = new StringWriter();

        var exitCode = AecApplication.Run(["init", "--repo", layout.Repository], output, error);

        Assert.Equal(1, exitCode);
        Assert.Contains("copilot apply failed", error.ToString(), StringComparison.Ordinal);
        Assert.Contains(externalEdit, File.ReadAllText(layout.Runtime("copilot")), StringComparison.Ordinal);
    }

    private static string Lines(params string[] lines) =>
        string.Join(Environment.NewLine, lines) + Environment.NewLine;

    private sealed class ObservedOutput(Action<string?> observe) : StringWriter
    {
        public override void WriteLine(string? value)
        {
            base.WriteLine(value);
            observe(value);
        }
    }
}
