namespace Aec.Tests;

[Collection(ProcessStateTestGroup.Name)]
public sealed class EnrolledApplyPreflightTests
{
    [Fact]
    public void PlansBothProviderRuntimesAtOneCommitWithoutWriting()
    {
        using var layout = new MigrationPortableCapturePreviewTests.Layout("codex", "copilot");
        layout.EditRuntime("codex", "Shared approval.", "Codex runtime edit.");
        layout.EditRuntime("copilot", "Shared approval.", "Copilot runtime edit.");
        var commit = layout.Files.Head();

        layout.Files.AssertNoChanges(() =>
        {
            var previews = ReadPreviews(layout.Repository);

            Assert.Collection(previews,
                codex =>
                {
                    Assert.Equal("codex", codex.Snapshot.Provider);
                    Assert.True(codex.WouldReplace);
                    Assert.NotNull(codex.CodexConfig);
                },
                copilot =>
                {
                    Assert.Equal("copilot", copilot.Snapshot.Provider);
                    Assert.True(copilot.WouldReplace);
                    Assert.Null(copilot.CodexConfig);
                });
            Assert.All(previews, preview => Assert.Equal(commit, preview.Snapshot.Commit));
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SkipsMissingOrUnmanagedRuntimesEvenWithCommittedTargets(bool keepCodex)
    {
        using var layout = new MigrationPortableCapturePreviewTests.Layout("codex", "copilot");
        File.WriteAllText(layout.Runtime("copilot"), "Personal Copilot instructions.\n");
        if (!keepCodex)
        {
            File.Delete(layout.Runtime("codex"));
        }

        layout.Files.AssertNoChanges(() =>
        {
            var previews = ReadPreviews(layout.Repository);
            Assert.Equal(keepCodex ? ["codex"] : Array.Empty<string>(),
                previews.Select(preview => preview.Snapshot.Provider));
        });
    }

    [Theory]
    [InlineData(false, "Committed target has unstaged changes")]
    [InlineData(true, "not bound to the selected AEC repository")]
    public void CliRejectsInvalidSecondProviderWithoutWriting(bool wrongBinding, string expectedDiagnostic)
    {
        using var layout = new MigrationPortableCapturePreviewTests.Layout("codex", "copilot");
        layout.EditRuntime("codex", "Shared approval.", "Codex runtime edit.");
        if (wrongBinding)
        {
            layout.EditRuntime("copilot", layout.Repository, Path.Combine(layout.Files.Root, "other-data"));
        }
        else
        {
            layout.Files.Write(layout.Target("copilot"), "Uncommitted Copilot target.\n");
        }

        layout.Files.AssertNoChanges(() =>
        {
            var result = TestApplication.Run("apply", "--repo", layout.Repository);

            Assert.Equal(1, result.ExitCode);
            Assert.Empty(result.Output);
            Assert.Contains("copilot apply preflight failed", result.Error, StringComparison.Ordinal);
            Assert.Contains(expectedDiagnostic, result.Error, StringComparison.Ordinal);
        });
    }

    private static IReadOnlyList<PortableApplyPreview> ReadPreviews(string repository) =>
        EnrolledApplyPreflight.Read(repository, AecApplication.ResolveCodexHome(null),
            AecApplication.ResolveCopilotHome(null));
}
