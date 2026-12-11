namespace Aec.Tests;

[Collection(ProcessStateTestGroup.Name)]
public sealed class SharedEnrollmentTests
{
    [Theory]
    [InlineData(true, false, "yes\n", true, false)]
    [InlineData(false, true, "yes\n", false, true)]
    [InlineData(true, true, "yes\nyes\n", true, true)]
    [InlineData(true, true, "yes\nno\n", true, false)]
    [InlineData(true, true, "no\nyes\n", false, true)]
    public void GuidedInitPreparesOnlySelectedHarnessesFromAnEmptyRepository(
        bool hasCodex, bool hasCopilot, string input, bool selectsCodex, bool selectsCopilot)
    {
        using var layout = new EnrollmentLayout(seedHistory: false, createCodexHome: hasCodex);
        const string codexInstructions = "Personal Codex instructions.\n";
        const string copilotInstructions = "Personal Copilot instructions.\n";
        if (hasCodex)
            File.WriteAllText(layout.CodexRuntime, codexInstructions);
        if (hasCopilot)
        {
            Directory.CreateDirectory(layout.CopilotHome);
            File.WriteAllText(layout.CopilotRuntime, copilotInstructions);
        }

        var prepared = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, input);

        Assert.True(prepared.ExitCode == 0, prepared.Error);
        Assert.Equal(hasCodex, prepared.Output.Contains("codex: enroll this harness", StringComparison.Ordinal));
        Assert.Equal(hasCopilot, prepared.Output.Contains("copilot: enroll this harness", StringComparison.Ordinal));
        Assert.Contains("Setup paused for review", prepared.Output, StringComparison.Ordinal);
        Assert.True(File.Exists(layout.SharedSource));
        Assert.True(File.Exists(layout.PlatformSource));
        AssertUncommittedGuidedSetup(layout.Repository);

        AssertHarnessDraft("codex", AecApplication.SourceRelativePath, layout.CodexHome,
            layout.CodexRuntime, codexInstructions, hasCodex, selectsCodex);
        AssertHarnessDraft("copilot", AecApplication.CopilotSourceRelativePath, layout.CopilotHome,
            layout.CopilotRuntime, copilotInstructions, hasCopilot, selectsCopilot);
        Assert.Equal(selectsCodex, File.Exists(Path.Combine(layout.Repository, AecApplication.ConfigSourceRelativePath)));

        void AssertHarnessDraft(string provider, string baseline, string home, string runtime,
            string instructions, bool installed, bool selected)
        {
            var baselinePath = Path.Combine(layout.Repository, baseline);
            var overlay = Path.Combine(layout.Repository, "environment", "providers", provider, "overlay.md");
            Assert.Equal(selected, File.Exists(baselinePath));
            Assert.Equal(selected, File.Exists(overlay));
            Assert.Equal(selected, File.Exists(layout.TargetPath(provider)));
            if (selected)
            {
                Assert.Contains(instructions, File.ReadAllText(baselinePath), StringComparison.Ordinal);
                Assert.Contains(layout.TargetRelativePath(provider), prepared.Output, StringComparison.Ordinal);
                var target = File.ReadAllText(layout.TargetPath(provider));
                var sections = InstructionSections.Parse(target, hasPlatform: true, hasProvider: true);
                Assert.Empty(sections.Shared);
                Assert.Equal(string.Empty, sections.Platform);
                Assert.Equal(string.Empty, sections.Provider);
            }

            Assert.Equal(installed, Directory.Exists(home));
            if (installed)
            {
                Assert.Equal(runtime, Assert.Single(Directory.EnumerateFileSystemEntries(home)));
                Assert.Equal(instructions, File.ReadAllText(runtime));
            }
        }
    }

    [Theory]
    [InlineData("no\nno\n", 0)]
    [InlineData("yes\n", 1)]
    public void GuidedInitLeavesAnEmptyRepositoryUnchangedWithoutCompleteConsent(string input, int exitCode)
    {
        using var layout = new EnrollmentLayout(seedHistory: false);
        Directory.CreateDirectory(layout.CopilotHome);

        var result = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, input);

        Assert.Equal(exitCode, result.ExitCode);
        Assert.Contains("codex: enroll this harness", result.Output, StringComparison.Ordinal);
        Assert.Contains("copilot: enroll this harness", result.Output, StringComparison.Ordinal);
        Assert.Empty(Directory.EnumerateFileSystemEntries(layout.Repository));
        Assert.Empty(Directory.EnumerateFileSystemEntries(layout.CodexHome));
        Assert.Empty(Directory.EnumerateFileSystemEntries(layout.CopilotHome));
    }

    [Fact]
    public void GuidedInitCapturesAndCommitsReviewedPersonalSkills()
    {
        using var layout = new EnrollmentLayout(seedHistory: false);
        var codex = WriteSkill(layout.CodexHome, "shared-test", "Codex copy");
        var copilot = WriteSkill(layout.CopilotHome, "shared-test", "Copilot copy");
        _ = WriteSkill(layout.CodexHome, "codex-test", "Codex-only copy");
        _ = WriteSkill(layout.CopilotHome, "copilot-test", "Copilot-only copy");
        const string asset = "asset[1].bin";
        byte[] payload = [0, 255, 13, 10];
        var sourceAsset = Path.Combine(Path.GetDirectoryName(copilot)!, asset);
        File.WriteAllBytes(sourceAsset, payload);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(sourceAsset, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        var noSource = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "yes\nyes\n");
        Assert.Equal(1, noSource.ExitCode);
        Assert.Empty(Directory.EnumerateFileSystemEntries(layout.Repository));

        var draft = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "yes\nyes\ncopilot\n");
        Assert.True(draft.ExitCode == 0, draft.Error);
        Assert.Contains("Keep which copy? [codex/copilot]", draft.Output, StringComparison.Ordinal);
        Assert.Contains("environment/skills/shared-test/" + asset, draft.Output, StringComparison.Ordinal);
        AssertUncommittedGuidedSetup(layout.Repository);
        var draftManifest = Path.Combine(layout.Repository, "environment", "skills", "shared-test", "SKILL.md");
        Assert.Contains("Copilot copy", File.ReadAllText(draftManifest), StringComparison.Ordinal);
        File.AppendAllText(draftManifest, "Reviewed edit.\n");
        GitProcess.RunRequired(layout.Repository, "Could not set fixture file mode", "config", "core.filemode", "false");
        var gitInfo = Path.Combine(layout.Repository, ".git", "info");
        Directory.CreateDirectory(gitInfo);
        File.AppendAllText(Path.Combine(gitInfo, "exclude"), "\n*.bin\n");

        var declined = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "yes\nno\n");
        Assert.Equal(1, declined.ExitCode);
        Assert.Contains("Apply cancelled", declined.Error, StringComparison.Ordinal);
        Assert.Contains("Codex copy", File.ReadAllText(codex), StringComparison.Ordinal);
        Assert.DoesNotContain("Reviewed edit", File.ReadAllText(copilot), StringComparison.Ordinal);
        var head = layout.Head();
        var treeEntry = TestGit.Run(layout.Repository, "ls-tree", "HEAD", "--", "environment/skills/shared-test/" + asset);
        Assert.StartsWith(OperatingSystem.IsWindows() ? "100644 blob " : "100755 blob ", treeEntry.Output,
            StringComparison.Ordinal);
        Assert.Empty(TestGit.Run(layout.Repository, "status", "--porcelain").Output);

        var resumed = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "yes\n");
        Assert.True(resumed.ExitCode == 0, resumed.Error);
        Assert.Contains("Reviewed edit", File.ReadAllText(codex), StringComparison.Ordinal);
        Assert.Equal(File.ReadAllBytes(draftManifest), File.ReadAllBytes(copilot));
        Assert.Equal(payload, File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(codex)!, asset)));
        Assert.True(File.Exists(Path.Combine(layout.CodexHome, "skills", "copilot-test", "SKILL.md")));
        Assert.True(File.Exists(Path.Combine(layout.CopilotHome, "skills", "codex-test", "SKILL.md")));
        Assert.Equal(head, layout.Head());
    }

    [Theory]
    [InlineData("")]
    [InlineData("no\n")]
    public void GuidedInitAppliesCommittedSkillsOnAttachmentAfterConfirmation(string refusal)
    {
        using var layout = new EnrollmentLayout(seedHistory: false);
        var source = WriteSkill(layout.CodexHome, "attached-test", "Committed copy");
        var draft = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "yes\n");
        Assert.True(draft.ExitCode == 0, draft.Error);
        var approved = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "yes\n");
        Assert.True(approved.ExitCode == 0, approved.Error);

        var root = Path.GetDirectoryName(layout.Repository)!;
        var clone = Path.Combine(root, "skills-clone");
        var cloneHome = Path.Combine(root, "new-codex-home");
        CloneWithoutConversion(layout.Repository, clone);
        var conflicting = WriteSkill(cloneHome, "attached-test", "Local copy");
        var unrelated = WriteSkill(cloneHome, "unrelated-test", "Unrelated copy");

        var declined = RunGuided(clone, cloneHome, layout.CopilotHome, "yes\n" + refusal);
        Assert.Equal(1, declined.ExitCode);
        Assert.Contains("Apply these skill changes? [yes/no]", declined.Output, StringComparison.Ordinal);
        Assert.Contains(Path.GetDirectoryName(conflicting)!, declined.Output, StringComparison.Ordinal);
        Assert.Contains("Local copy", File.ReadAllText(conflicting), StringComparison.Ordinal);

        var applied = RunGuided(clone, cloneHome, layout.CopilotHome, "yes\n");
        Assert.True(applied.ExitCode == 0, applied.Error);
        Assert.Equal(File.ReadAllBytes(source), File.ReadAllBytes(conflicting));
        Assert.Contains("Unrelated copy", File.ReadAllText(unrelated), StringComparison.Ordinal);

        var repeat = RunGuided(clone, cloneHome, layout.CopilotHome, "");
        Assert.True(repeat.ExitCode == 0, repeat.Error);
        Assert.DoesNotContain("Apply these skill changes?", repeat.Output, StringComparison.Ordinal);
        Assert.Equal(layout.Head(), TestGit.Run(clone, "rev-parse", "HEAD").Output.Trim());
        Assert.Empty(TestGit.Run(clone, "status", "--porcelain").Output);
    }

    [Fact]
    public void GuidedInitResumesEmptyRepositoryReviewWithoutOverwritingAuthorEdits()
    {
        using var layout = new EnrollmentLayout(seedHistory: false);
        var prepared = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "yes\n");
        Assert.True(prepared.ExitCode == 0, prepared.Error);
        var baseline = Path.Combine(layout.Repository, AecApplication.SourceRelativePath);
        var baselineBefore = File.ReadAllBytes(baseline);
        const string authoredInstructions = "Shared instructions written during review.\n";
        File.WriteAllText(layout.SharedSource, authoredInstructions);

        var retry = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "");

        Assert.True(retry.ExitCode == 0, retry.Error);
        Assert.Contains("Setup paused for review", retry.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("enroll this harness", retry.Output, StringComparison.Ordinal);
        Assert.Equal(authoredInstructions, File.ReadAllText(layout.SharedSource));
        Assert.Equal(baselineBefore, File.ReadAllBytes(baseline));
        AssertUncommittedGuidedSetup(layout.Repository);
        Assert.Empty(Directory.EnumerateFileSystemEntries(layout.CodexHome));
    }

    [Fact]
    public void GuidedInitCapturesSkillsWhenResumingAnOlderInstructionDraft()
    {
        using var layout = new EnrollmentLayout(seedHistory: false);
        var prepared = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "yes\n");
        Assert.True(prepared.ExitCode == 0, prepared.Error);
        GitProcess.RunRequired(layout.Repository, "Could not simulate an older draft",
            "config", "--local", "--unset", "aec.guidedInitSkillsCaptured");
        var local = WriteSkill(layout.CodexHome, "older-draft-test", "Local skill");

        var review = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "");

        Assert.True(review.ExitCode == 0, review.Error);
        const string skillPath = "environment/skills/older-draft-test/SKILL.md";
        Assert.Contains(skillPath, review.Output, StringComparison.Ordinal);
        Assert.Equal(File.ReadAllBytes(local), File.ReadAllBytes(Path.Combine(layout.Repository, skillPath)));
        AssertUncommittedGuidedSetup(layout.Repository);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void GuidedInitCommitsAndAppliesReviewedDraftsOnce(bool codex, bool copilot)
    {
        using var layout = new EnrollmentLayout(seedHistory: false, createCodexHome: codex);
        if (copilot)
        {
            Directory.CreateDirectory(layout.CopilotHome);
        }

        var consent = codex && copilot ? "yes\nyes\n" : "yes\n";
        var prepared = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, consent);
        Assert.True(prepared.ExitCode == 0, prepared.Error);

        const string shared = "Reviewed shared instructions.\n";
        const string policy = "Reviewed platform policy.\n";
        const string codexOverlay = "Reviewed Codex overlay.\n";
        const string copilotOverlay = "Reviewed Copilot overlay.\n";
        File.WriteAllText(layout.SharedSource, shared);
        File.WriteAllText(layout.PlatformSource, policy);
        if (codex)
        {
            File.WriteAllText(layout.OverlayPath("codex"), codexOverlay);
        }
        if (copilot)
        {
            File.WriteAllText(layout.OverlayPath("copilot"), copilotOverlay);
        }

        var review = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "");
        Assert.True(review.ExitCode == 0, review.Error);
        AssertUncommittedGuidedSetup(layout.Repository);
        if (codex)
        {
            Assert.Contains(layout.TargetRelativePath("codex"), review.Output, StringComparison.Ordinal);
            Assert.Equal(InstructionSections.Render(shared, policy, codexOverlay),
                File.ReadAllText(layout.TargetPath("codex")));
        }
        if (copilot)
        {
            Assert.Contains(layout.TargetRelativePath("copilot"), review.Output, StringComparison.Ordinal);
            Assert.Equal(InstructionSections.Render(shared, policy, copilotOverlay),
                File.ReadAllText(layout.TargetPath("copilot")));
        }

        _ = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "no\n");
        AssertUncommittedGuidedSetup(layout.Repository);
        Assert.False(File.Exists(layout.CodexRuntime));
        Assert.False(File.Exists(layout.CopilotRuntime));

        var approved = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "yes\n");
        Assert.True(approved.ExitCode == 0, approved.Error);
        var head = layout.Head();
        var count = TestGit.Run(layout.Repository, "rev-list", "--count", "HEAD");
        Assert.True(count.ExitCode == 0, count.Error);
        Assert.Equal("1", count.Output.Trim());
        Assert.Empty(TestGit.Run(layout.Repository, "status", "--porcelain").Output);
        Assert.Empty(TestGit.Run(layout.Repository, "remote").Output);
        AssertDeployment("codex", codex, layout.CodexHome, layout.CodexRuntime, codexOverlay);
        AssertDeployment("copilot", copilot, layout.CopilotHome, layout.CopilotRuntime, copilotOverlay);

        var repeat = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "");
        Assert.True(repeat.ExitCode == 0, repeat.Error);
        var apply = RunWithHarnessHomes(layout.CodexHome, layout.CopilotHome, "",
            "apply", "--repo", layout.Repository);
        Assert.True(apply.ExitCode == 0, apply.Error);
        Assert.Contains(codex ? "codex: unchanged" : "codex: skipped", apply.Output, StringComparison.Ordinal);
        Assert.Contains(copilot ? "copilot: unchanged" : "copilot: skipped", apply.Output, StringComparison.Ordinal);
        Assert.Equal(head, layout.Head());
        Assert.Empty(TestGit.Run(layout.Repository, "status", "--porcelain").Output);

        void AssertDeployment(string provider, bool selected, string home, string runtime, string overlay)
        {
            Assert.Equal(selected, File.Exists(runtime));
            Assert.Equal(selected, File.Exists(Path.Combine(home, "skills", "aec", "SKILL.md")));
            if (!selected)
            {
                return;
            }

            var instructions = File.ReadAllText(runtime);
            Assert.Contains(shared, instructions, StringComparison.Ordinal);
            Assert.Contains(policy, instructions, StringComparison.Ordinal);
            Assert.Contains(overlay, instructions, StringComparison.Ordinal);
            var status = TestApplication.Run(provider, "status", "--repo", layout.Repository, "--home", home);
            Assert.True(status.ExitCode == 0, status.Error);
            Assert.Contains("in_sync", status.Output, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("codex", false)]
    [InlineData("copilot", false)]
    [InlineData("codex", true)]
    [InlineData("copilot", true)]
    public void GuidedInitPreservesLiveEditsMadeAfterDraftCreation(string provider, bool legacyDraft)
    {
        var codex = provider == "codex";
        using var layout = new EnrollmentLayout(seedHistory: false, createCodexHome: codex);
        if (!codex)
        {
            Directory.CreateDirectory(layout.CopilotHome);
        }

        var runtime = codex ? layout.CodexRuntime : layout.CopilotRuntime;
        var baseline = Path.Combine(layout.Repository,
            codex ? AecApplication.SourceRelativePath : AecApplication.CopilotSourceRelativePath);
        const string original = "Existing instructions.\n";
        const string edited = original + "Edited during review.\n";
        File.WriteAllText(runtime, original);
        var draft = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "yes\n");
        Assert.True(draft.ExitCode == 0, draft.Error);
        if (legacyDraft)
        {
            var marker = TestGit.Run(layout.Repository, "config", "--local", "aec.guidedInitProviders", provider);
            Assert.True(marker.ExitCode == 0, marker.Error);
        }

        var capturedBaseline = File.ReadAllBytes(baseline);
        File.WriteAllText(layout.SharedSource, "Reviewed shared instructions.\n");
        File.WriteAllText(runtime, edited);

        var stopped = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "yes\n");

        Assert.Equal(1, stopped.ExitCode);
        Assert.Contains("changed since", stopped.Error, StringComparison.Ordinal);
        Assert.Contains(runtime, stopped.Error, StringComparison.Ordinal);
        AssertUncommittedGuidedSetup(layout.Repository);
        Assert.Equal(edited, File.ReadAllText(runtime));
        Assert.Equal(capturedBaseline, File.ReadAllBytes(baseline));
        Assert.Equal("Reviewed shared instructions.\n", File.ReadAllText(layout.SharedSource));

        File.WriteAllText(runtime, original);
        var resumed = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "yes\n");

        Assert.True(resumed.ExitCode == 0, resumed.Error);
        Assert.Contains("Reviewed shared instructions.", File.ReadAllText(runtime), StringComparison.Ordinal);
        Assert.Equal(capturedBaseline, File.ReadAllBytes(baseline));
    }

    [Theory]
    [InlineData("yes\nyes\nyes\n", 0, true)]
    [InlineData("no\n", 1, false)]
    [InlineData("yes\nno\n", 1, false)]
    [InlineData("yes\n", 1, false)]
    [InlineData("yes\nyes\nno\n", 0, false)]
    public void GuidedInitRebindsExistingPortableHarnessesOnlyAfterConfirmation(
        string responses, int expectedExitCode, bool completes)
    {
        using var original = new EnrollmentLayout(seedHistory: false);
        Directory.CreateDirectory(original.CopilotHome);
        var prepared = RunGuided(original.Repository, original.CodexHome, original.CopilotHome, "yes\nyes\n");
        Assert.True(prepared.ExitCode == 0, prepared.Error);
        var initialized = RunGuided(original.Repository, original.CodexHome, original.CopilotHome, "yes\n");
        Assert.True(initialized.ExitCode == 0, initialized.Error);
        var originalHead = original.Head();
        var platform = RenderCommand.CurrentPlatform();
        var codexRuntime = AecInstructionBlock.MergeForPortableTarget(
            "Existing Codex instructions.\n"u8.ToArray(), original.Repository, platform, includeChatGptGuidance: true);
        var copilotRuntime = CopilotInstructionBlock.MergeForPortableTarget(
            "Existing Copilot instructions.\n"u8.ToArray(), original.Repository, platform);
        File.WriteAllBytes(original.CodexRuntime, codexRuntime);
        File.WriteAllBytes(original.CopilotRuntime, copilotRuntime);

        using var next = new EnrollmentLayout(seedHistory: false);
        var draft = RunGuided(next.Repository, original.CodexHome, original.CopilotHome, "yes\nyes\n");
        Assert.True(draft.ExitCode == 0, draft.Error);
        AssertUncommittedGuidedSetup(next.Repository);
        Assert.Equal(codexRuntime, File.ReadAllBytes(original.CodexRuntime));
        Assert.Equal(copilotRuntime, File.ReadAllBytes(original.CopilotRuntime));

        var result = RunGuided(next.Repository, original.CodexHome, original.CopilotHome, responses);

        Assert.Equal(expectedExitCode, result.ExitCode);
        Assert.Contains($"AEC was bound to {original.Repository}, do you want to use {next.Repository}",
            result.Output, StringComparison.Ordinal);
        Assert.Equal(originalHead, original.Head());
        Assert.Empty(TestGit.Run(original.Repository, "status", "--porcelain").Output);

        if (!completes)
        {
            AssertUncommittedGuidedSetup(next.Repository);
            Assert.Equal(codexRuntime, File.ReadAllBytes(original.CodexRuntime));
            Assert.Equal(copilotRuntime, File.ReadAllBytes(original.CopilotRuntime));
            return;
        }

        Assert.Contains("Setup complete.", result.Output, StringComparison.Ordinal);
        Assert.Equal("1", TestGit.Run(next.Repository, "rev-list", "--count", "HEAD").Output.Trim());
        Assert.Empty(TestGit.Run(next.Repository, "status", "--porcelain").Output);
        var codexBinding = AecInstructionBlock.ReadRepositoryBinding(File.ReadAllBytes(original.CodexRuntime));
        var copilotBinding = CopilotInstructionBlock.ReadManagedBinding(File.ReadAllBytes(original.CopilotRuntime));
        Assert.Equal(next.Repository, codexBinding?.Repository);
        Assert.Equal(next.Repository, copilotBinding?.Repository);
        Assert.Equal(platform, codexBinding?.Platform);
        Assert.Equal(platform, copilotBinding?.Platform);
        Assert.True(AecInstructionBlock.IncludesChatGptGuidance(codexBinding?.Version));
        Assert.Contains("Existing Codex instructions.",
            File.ReadAllText(Path.Combine(next.Repository, AecApplication.SourceRelativePath)), StringComparison.Ordinal);
        Assert.Contains("Existing Copilot instructions.",
            File.ReadAllText(Path.Combine(next.Repository, AecApplication.CopilotSourceRelativePath)), StringComparison.Ordinal);
    }

    [Fact]
    public void GuidedInitRejectsAnInstructionBlockAboveTheHighestSupportedVersion()
    {
        using var original = new EnrollmentLayout();
        using var next = new EnrollmentLayout(seedHistory: false);
        var originalHead = original.Head();
        var current = AecInstructionBlock.MergeForPortableTarget(
            "Existing instructions.\n"u8.ToArray(), original.Repository,
            RenderCommand.CurrentPlatform(), includeChatGptGuidance: true);
        var binding = Assert.IsType<AecInstructionBlock.RepositoryBinding>(
            AecInstructionBlock.ReadRepositoryBinding(current));
        var currentMarker = FormattableString.Invariant($"<!-- AEC:BEGIN version={binding.Version} -->");
        var future = AecInstructionBlock.HighestSupportedVersion + 1;
        var futureMarker = FormattableString.Invariant($"<!-- AEC:BEGIN version={future} -->");
        var text = System.Text.Encoding.UTF8.GetString(current);
        Assert.Contains(currentMarker, text, StringComparison.Ordinal);
        var runtime = System.Text.Encoding.UTF8.GetBytes(text.Replace(currentMarker, futureMarker, StringComparison.Ordinal));
        File.WriteAllBytes(original.CodexRuntime, runtime);

        var result = RunGuided(next.Repository, original.CodexHome, original.CopilotHome, "yes\n");

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("newer unsupported AEC block version", result.Error, StringComparison.Ordinal);
        Assert.Empty(Directory.EnumerateFileSystemEntries(next.Repository));
        Assert.Equal(runtime, File.ReadAllBytes(original.CodexRuntime));
        Assert.Equal(originalHead, original.Head());
        Assert.Empty(TestGit.Run(original.Repository, "status", "--porcelain").Output);
    }

    [Fact]
    public void GuidedInitAttachesToACloneOfACopilotOnlyBootstrap()
    {
        using var layout = new EnrollmentLayout(seedHistory: false, createCodexHome: false);
        Directory.CreateDirectory(layout.CopilotHome);
        var prepared = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "yes\n");
        Assert.True(prepared.ExitCode == 0, prepared.Error);
        var approved = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "yes\n");
        Assert.True(approved.ExitCode == 0, approved.Error);

        var root = Path.GetDirectoryName(layout.Repository)!;
        var clone = Path.Combine(root, "copilot-clone");
        var copilotHome = Path.Combine(root, "copilot-clone-home");
        Directory.CreateDirectory(copilotHome);
        CloneWithoutConversion(layout.Repository, clone);

        var attached = RunGuided(clone, layout.CodexHome, copilotHome, "yes\n");

        Assert.True(attached.ExitCode == 0, attached.Error);
        Assert.Contains("copilot: attaching committed target", attached.Output, StringComparison.Ordinal);
        Assert.Contains(clone, File.ReadAllText(Path.Combine(copilotHome, "copilot-instructions.md")),
            StringComparison.Ordinal);
        Assert.Equal(layout.Head(), TestGit.Run(clone, "rev-parse", "HEAD").Output.Trim());
        Assert.Empty(TestGit.Run(clone, "status", "--porcelain").Output);
        var apply = RunWithHarnessHomes(layout.CodexHome, copilotHome, "", "apply", "--repo", clone);
        Assert.Equal(0, apply.ExitCode);
        Assert.Contains("copilot: unchanged", apply.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void GuidedInitResumesAfterAttachmentStopsWithoutCreatingAnotherCommit()
    {
        using var layout = new EnrollmentLayout(seedHistory: false);
        Directory.CreateDirectory(layout.CopilotHome);
        var skill = Path.Combine(layout.CopilotHome, "skills", "aec", "SKILL.md");
        Directory.CreateDirectory(Path.GetDirectoryName(skill)!);
        File.WriteAllText(skill, "Existing custom skill.");
        var draft = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "yes\nyes\n");
        Assert.True(draft.ExitCode == 0, draft.Error);

        var stopped = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "yes\n");

        Assert.Equal(1, stopped.ExitCode);
        Assert.Contains("Existing AEC skill conflicts", stopped.Error, StringComparison.Ordinal);
        var commit = layout.Head();
        Assert.True(File.Exists(layout.CodexRuntime));
        File.AppendAllText(layout.CodexRuntime, "Edited after Codex attached.\n");
        var codex = File.ReadAllBytes(layout.CodexRuntime);
        Assert.False(File.Exists(layout.CopilotRuntime));
        Assert.Equal("Existing custom skill.", File.ReadAllText(skill));

        File.Delete(skill);
        const string pendingInstructions = "Added before retrying setup.\n";
        File.WriteAllText(layout.CopilotRuntime, pendingInstructions);
        var changed = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "");

        Assert.Equal(1, changed.ExitCode);
        Assert.Contains("changed since", changed.Error, StringComparison.Ordinal);
        Assert.Contains(layout.CopilotRuntime, changed.Error, StringComparison.Ordinal);
        Assert.Equal(commit, layout.Head());
        Assert.Equal(codex, File.ReadAllBytes(layout.CodexRuntime));
        Assert.Equal(pendingInstructions, File.ReadAllText(layout.CopilotRuntime));

        File.Delete(layout.CopilotRuntime);
        var resumed = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "");

        Assert.True(resumed.ExitCode == 0, resumed.Error);
        Assert.Equal(commit, layout.Head());
        Assert.Equal(codex, File.ReadAllBytes(layout.CodexRuntime));
        Assert.True(File.Exists(layout.CopilotRuntime));
    }

    [Fact]
    public void GuidedInitAndApplyLeaveADeclinedHarnessBoundToItsOtherRepository()
    {
        using var layout = new EnrollmentLayout(seedHistory: false);
        Directory.CreateDirectory(layout.CopilotHome);
        var otherRepository = Path.Combine(Path.GetDirectoryName(layout.Repository)!, "other-data");
        var previous = CopilotInstructionBlock.Merge("Keep these instructions.\n"u8.ToArray(), otherRepository);
        File.WriteAllBytes(layout.CopilotRuntime, previous);
        var draft = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "yes\nno\n");
        Assert.True(draft.ExitCode == 0, draft.Error);

        var setup = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "yes\n");
        Assert.True(setup.ExitCode == 0, setup.Error);
        var apply = RunWithHarnessHomes(layout.CodexHome, layout.CopilotHome, "",
            "apply", "--repo", layout.Repository);

        Assert.True(apply.ExitCode == 0, apply.Error);
        Assert.Contains("codex: unchanged", apply.Output, StringComparison.Ordinal);
        Assert.Contains("copilot: skipped", apply.Output, StringComparison.Ordinal);
        Assert.Equal(previous, File.ReadAllBytes(layout.CopilotRuntime));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GuidedInitRejectsAnUnexpectedNonEmptyDirectory(bool hasUnbornGitRepository)
    {
        using var layout = new EnrollmentLayout(seedHistory: false);
        if (hasUnbornGitRepository)
        {
            var init = TestGit.Run(layout.Repository, "init", "--quiet", "--template=", "--initial-branch=main");
            Assert.True(init.ExitCode == 0, init.Error);
        }

        var unexpected = Path.Combine(layout.Repository, "keep.txt");
        File.WriteAllText(unexpected, "Keep this file.\n");

        var result = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "yes\n");

        Assert.Equal(1, result.ExitCode);
        Assert.DoesNotContain("enroll this harness", result.Output, StringComparison.Ordinal);
        string[] expectedEntries = hasUnbornGitRepository ? [".git", "keep.txt"] : ["keep.txt"];
        var entries = Directory.EnumerateFileSystemEntries(layout.Repository)
            .Select(Path.GetFileName).Order(StringComparer.Ordinal);
        Assert.Equal(expectedEntries, entries);
        Assert.Equal("Keep this file.\n", File.ReadAllText(unexpected));
        Assert.Empty(Directory.EnumerateFileSystemEntries(layout.CodexHome));
        if (hasUnbornGitRepository)
            AssertUncommittedGuidedSetup(layout.Repository);
    }

    private static void AssertUncommittedGuidedSetup(string repository)
    {
        var branch = TestGit.Run(repository, "symbolic-ref", "--short", "HEAD");
        Assert.True(branch.ExitCode == 0, branch.Error);
        Assert.Equal("main", branch.Output.Trim());
        Assert.Equal(1, TestGit.Run(repository, "rev-parse", "--verify", "--quiet", "HEAD").ExitCode);
        var staged = TestGit.Run(repository, "ls-files", "--stage");
        Assert.True(staged.ExitCode == 0, staged.Error);
        Assert.Empty(staged.Output);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void GuidedInitAttachesTheInstalledProvidersToAClone(bool codex, bool copilot)
    {
        using var layout = new EnrollmentLayout();
        if (codex)
        {
            layout.CommitAuthoredSources("codex");
            Assert.Equal(0, layout.Enroll("codex").ExitCode);
            layout.CommitSetupFiles(layout.TargetRelativePath("codex"));
        }
        if (copilot)
        {
            layout.InitializeCopilot();
            layout.CommitAuthoredSources("copilot");
            Assert.Equal(0, layout.Enroll("copilot").ExitCode);
            layout.CommitSetupFiles(layout.TargetRelativePath("copilot"));
        }

        var root = Path.GetDirectoryName(layout.Repository)!;
        var pulled = Path.Combine(root, "pulled");
        var codexHome = Path.Combine(root, "new-codex");
        var copilotHome = Path.Combine(root, "new-copilot");
        CloneWithoutConversion(layout.Repository, pulled);
        if (codex)
            Directory.CreateDirectory(codexHome);
        if (copilot)
            Directory.CreateDirectory(copilotHome);

        var declined = RunGuided(pulled, codexHome, copilotHome, "no\n");
        Assert.Equal(1, declined.ExitCode);
        Assert.Contains("attachment declined", declined.Output, StringComparison.Ordinal);
        Assert.DoesNotContain(": unchanged", declined.Output, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(codexHome, "AGENTS.md")));
        Assert.False(File.Exists(Path.Combine(copilotHome, "copilot-instructions.md")));

        var attached = RunGuided(pulled, codexHome, copilotHome, "yes\nyes\n");
        Assert.True(attached.ExitCode == 0, attached.Error);
        Assert.Equal(codex, File.Exists(Path.Combine(codexHome, "skills", "aec", "SKILL.md")));
        Assert.Equal(copilot, File.Exists(Path.Combine(copilotHome, "skills", "aec", "SKILL.md")));
        Assert.DoesNotContain("targeted setup", attached.Error, StringComparison.Ordinal);
        Assert.Equal(layout.Head(), TestGit.Run(pulled, "rev-parse", "HEAD").Output.Trim());
        Assert.Empty(TestGit.Run(pulled, "status", "--porcelain").Output);

        var runtimes = new Dictionary<string, string>();
        if (codex)
            runtimes.Add("codex", Path.Combine(codexHome, "AGENTS.md"));
        if (copilot)
            runtimes.Add("copilot", Path.Combine(copilotHome, "copilot-instructions.md"));
        var expected = runtimes.Values.ToDictionary(path => path, File.ReadAllText);
        foreach (var path in runtimes.Values)
        {
            Assert.Contains("Shared approval.", expected[path], StringComparison.Ordinal);
            File.WriteAllText(path, expected[path].Replace("Shared approval.", "Local runtime edit.",
                StringComparison.Ordinal));
        }

        var repeat = RunGuided(pulled, codexHome, copilotHome, "");
        Assert.True(repeat.ExitCode == 0, repeat.Error);
        Assert.DoesNotContain("do you want to use", repeat.Output, StringComparison.Ordinal);
        foreach (var (provider, path) in runtimes)
        {
            Assert.Contains($"{provider}: unchanged", attached.Output, StringComparison.Ordinal);
            Assert.Contains($"{provider}: applied", repeat.Output, StringComparison.Ordinal);
            Assert.Equal(expected[path], File.ReadAllText(path));
        }
    }

    [Fact]
    public void GuidedInitPreparesMissingPolicyAndTargetAndPreservesTheReviewOnRetry()
    {
        using var layout = new EnrollmentLayout();
        layout.CommitAuthoredSources("codex", includePlatformPolicy: false);
        var head = layout.Head();

        var declined = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "no\n");
        Assert.Equal(0, declined.ExitCode);
        Assert.Contains("enrollment skipped", declined.Output, StringComparison.Ordinal);
        Assert.False(File.Exists(layout.PlatformSource));

        var prepared = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "yes\n");
        Assert.True(prepared.ExitCode == 0, prepared.Error);
        Assert.DoesNotContain("codex: unchanged", prepared.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("codex: applied", prepared.Output, StringComparison.Ordinal);
        Assert.Equal(0, new FileInfo(layout.PlatformSource).Length);
        var target = File.ReadAllBytes(layout.TargetPath("codex"));
        Assert.Equal(head, layout.Head());

        var retry = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "");
        Assert.Equal(0, retry.ExitCode);
        Assert.Contains("paused for review", retry.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("codex: unchanged", retry.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("codex: applied", retry.Output, StringComparison.Ordinal);
        Assert.Equal(target, File.ReadAllBytes(layout.TargetPath("codex")));
        Assert.Equal(head, layout.Head());

        layout.CommitSetupFiles(layout.PlatformRelativePath, layout.TargetRelativePath("codex"));
        var completed = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "");
        Assert.True(completed.ExitCode == 0, completed.Error);
        Assert.Contains("codex: attaching committed target", completed.Output, StringComparison.Ordinal);
        Assert.Contains("codex: unchanged", completed.Output, StringComparison.Ordinal);
        Assert.Contains("in_sync", TestApplication.Run("codex", "status", "--repo", layout.Repository,
            "--home", layout.CodexHome).Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Keep the destination platform policy.\n")]
    public void GuidedInitEnrollsBothProvidersOnAFirstPlatform(string? existingPolicy)
    {
        using var layout = new EnrollmentLayout();
        layout.InitializeCopilot();
        layout.CommitAuthoredSources("codex", includePlatformPolicy: false);
        layout.CommitAuthoredSources("copilot", includePlatformPolicy: false);

        var platform = RenderCommand.CurrentPlatform();
        var sourcePlatform = platform == AecIdentifiers.MacOsArm64
            ? AecIdentifiers.LinuxArm64
            : AecIdentifiers.MacOsArm64;
        var sourcePolicy = $"environment/platforms/{sourcePlatform}/policy.md";
        const string sourceInstructions = "Source platform instructions.\n";
        WriteSourceFile(sourcePolicy, sourceInstructions);
        var shared = File.ReadAllText(layout.SharedSource);
        foreach (var provider in new[] { "codex", "copilot" })
        {
            var target = layout.TargetRelativePath(provider).Replace(
                $"targets/{platform}/", $"targets/{sourcePlatform}/", StringComparison.Ordinal);
            WriteSourceFile(target, InstructionSections.Render(
                shared, sourceInstructions, File.ReadAllText(layout.OverlayPath(provider))));
        }
        if (existingPolicy is not null)
            WriteSourceFile(layout.PlatformRelativePath, existingPolicy);
        layout.CommitSetupFiles("environment");

        var root = Path.GetDirectoryName(layout.Repository)!;
        var clone = Path.Combine(root, "destination");
        CloneWithoutConversion(layout.Repository, clone);
        var codexHome = Directory.CreateDirectory(Path.Combine(root, "destination-codex")).FullName;
        var copilotHome = Directory.CreateDirectory(Path.Combine(root, "destination-copilot")).FullName;
        var policyPath = Path.Combine(clone, layout.PlatformRelativePath);
        var expectedPolicy = existingPolicy ?? string.Empty;

        var head = layout.Head();
        foreach (var provider in new[] { "codex", "copilot" })
        {
            var relativeTarget = layout.TargetRelativePath(provider);
            var targetPath = Path.Combine(clone, relativeTarget);
            var prepared = RunGuided(clone, codexHome, copilotHome, "yes\nyes\n");
            Assert.True(prepared.ExitCode == 0, prepared.Error);
            Assert.Contains($"enrolled {relativeTarget}", prepared.Output, StringComparison.Ordinal);
            Assert.Contains("paused for review", prepared.Output, StringComparison.Ordinal);
            Assert.DoesNotContain(": applied", prepared.Output, StringComparison.Ordinal);
            Assert.Equal(expectedPolicy, File.ReadAllText(policyPath));

            var reviewFiles = new[] { relativeTarget };
            if (provider == "codex" && existingPolicy is null)
            {
                Assert.Contains($"created {layout.PlatformRelativePath}", prepared.Output, StringComparison.Ordinal);
                reviewFiles = [layout.PlatformRelativePath, relativeTarget];
            }
            else
            {
                Assert.DoesNotContain($"created {layout.PlatformRelativePath}", prepared.Output, StringComparison.Ordinal);
            }

            var target = File.ReadAllBytes(targetPath);
            var retry = RunGuided(clone, codexHome, copilotHome, "");
            Assert.True(retry.ExitCode == 0, retry.Error);
            Assert.Contains("paused for review", retry.Output, StringComparison.Ordinal);
            Assert.DoesNotContain(": applied", retry.Output, StringComparison.Ordinal);
            Assert.Equal(head, Git("rev-parse", "HEAD").Trim());
            Assert.Equal(target, File.ReadAllBytes(targetPath));
            Assert.Equal(expectedPolicy, File.ReadAllText(policyPath));

            Git(["add", "--", .. reviewFiles]);
            Git("commit", "-m", $"Review {provider} enrollment");
            head = Git("rev-parse", "HEAD").Trim();
        }

        for (var run = 0; run < 2; run++)
        {
            var completed = RunGuided(clone, codexHome, copilotHome, "");
            Assert.True(completed.ExitCode == 0, completed.Error);
            Assert.Contains("codex: unchanged", completed.Output, StringComparison.Ordinal);
            Assert.Contains("copilot: unchanged", completed.Output, StringComparison.Ordinal);
        }
        AssertInSync("codex", codexHome);
        AssertInSync("copilot", copilotHome);
        Assert.Equal(head, Git("rev-parse", "HEAD").Trim());
        Assert.Empty(Git("status", "--porcelain"));

        void WriteSourceFile(string relativePath, string content)
        {
            var path = Path.Combine(layout.Repository, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
        }

        string Git(params string[] arguments) =>
            GitProcess.RunRequired(clone, "Could not update or inspect the enrollment fixture", arguments).Output;

        void AssertInSync(string provider, string home)
        {
            var status = TestApplication.Run(provider, "status", "--repo", clone, "--home", home);
            Assert.True(status.ExitCode == 0, status.Error);
            Assert.Contains("in_sync", status.Output, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void GuidedInitAppliesOnlyAttachedProvidersWhenAnotherEnrollmentIsDeclined()
    {
        using var layout = new EnrollmentLayout();
        layout.InitializeCopilot();
        layout.CommitAuthoredSources("codex");
        Assert.Equal(0, layout.Enroll("codex").ExitCode);
        layout.CommitSetupFiles(layout.TargetRelativePath("codex"));
        var copilotBefore = File.ReadAllBytes(layout.CopilotRuntime);

        var result = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "no\n");

        Assert.True(result.ExitCode == 0, result.Error);
        Assert.Contains("copilot: enrollment skipped", result.Output, StringComparison.Ordinal);
        Assert.Contains("codex: unchanged", result.Output, StringComparison.Ordinal);
        Assert.Equal(copilotBefore, File.ReadAllBytes(layout.CopilotRuntime));
        Assert.False(File.Exists(layout.TargetPath("copilot")));
    }

    [Fact]
    public void GuidedInitOffersAnUnenrolledCopilotAndResumesAfterBaselineReview()
    {
        using var layout = new EnrollmentLayout();
        layout.CommitAuthoredSources("copilot");
        Directory.CreateDirectory(layout.CopilotHome);
        File.WriteAllText(layout.CopilotRuntime, "Personal Copilot instructions.\n");
        var head = layout.Head();

        var offered = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "no\nyes\n");
        Assert.True(offered.ExitCode == 0, offered.Error);
        var baseline = Path.Combine(layout.Repository, AecApplication.CopilotSourceRelativePath);
        Assert.Contains("Personal Copilot instructions.", File.ReadAllText(baseline), StringComparison.Ordinal);
        Assert.False(File.Exists(layout.TargetPath("copilot")));
        Assert.Equal(head, layout.Head());

        var retry = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "");
        Assert.Equal(0, retry.ExitCode);
        Assert.Contains(AecApplication.CopilotSourceRelativePath, retry.Output, StringComparison.Ordinal);

        layout.CommitSetupFiles(AecApplication.CopilotSourceRelativePath);
        var prepared = RunGuided(layout.Repository, layout.CodexHome, layout.CopilotHome, "no\nyes\n");
        Assert.True(prepared.ExitCode == 0, prepared.Error);
        Assert.True(File.Exists(layout.TargetPath("copilot")));
    }

    private static CommandResult RunGuided(string repository, string codexHome, string copilotHome, string input) =>
        RunWithHarnessHomes(codexHome, copilotHome, input, "init", "--repo", repository);

    private static string WriteSkill(string home, string name, string body)
    {
        var directory = Path.Combine(home, "skills", name);
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "SKILL.md");
        File.WriteAllText(path, $"---\nname: {name}\n---\n{body}\n");
        return path;
    }

    private static CommandResult RunWithHarnessHomes(
        string codexHome, string copilotHome, string input, params string[] arguments)
    {
        var previousCodex = Environment.GetEnvironmentVariable("CODEX_HOME");
        var previousCopilot = Environment.GetEnvironmentVariable("COPILOT_HOME");
        try
        {
            Environment.SetEnvironmentVariable("CODEX_HOME", codexHome);
            Environment.SetEnvironmentVariable("COPILOT_HOME", copilotHome);
            return TestApplication.Run(new StringReader(input), arguments);
        }
        finally
        {
            Environment.SetEnvironmentVariable("CODEX_HOME", previousCodex);
            Environment.SetEnvironmentVariable("COPILOT_HOME", previousCopilot);
        }
    }

    [Fact]
    public void CodexEnrollmentCreatesOnlyItsTargetWithoutRuntimeOrCommitChanges()
    {
        using var layout = new EnrollmentLayout();
        layout.CommitAuthoredSources("codex");
        var head = layout.Head();
        var runtime = File.ReadAllBytes(layout.CodexRuntime);

        var first = layout.Enroll("codex");
        var second = layout.Enroll("codex");

        Assert.Equal(0, first.ExitCode);
        Assert.Equal($"enrolled {layout.TargetRelativePath("codex")}{Environment.NewLine}", first.Output);
        Assert.Equal(0, second.ExitCode);
        Assert.Equal($"unchanged{Environment.NewLine}", second.Output);
        Assert.Equal(head, layout.Head());
        Assert.Equal(runtime, File.ReadAllBytes(layout.CodexRuntime));
        Assert.False(Directory.Exists(Path.GetDirectoryName(layout.TargetPath("copilot"))));

        var sections = InstructionSections.Parse(File.ReadAllText(layout.TargetPath("codex")), true, true);
        Assert.Equal("Shared approval.\n", sections.Shared);
        Assert.Equal("Local paths.\n", sections.Platform);
        Assert.Equal("Codex mechanics.\n", sections.Provider);
    }

    [Fact]
    public void CopilotEnrollmentCreatesOnlyItsTarget()
    {
        using var layout = new EnrollmentLayout();
        layout.InitializeCopilot();
        layout.CommitAuthoredSources("copilot");
        var head = layout.Head();
        var runtime = File.ReadAllBytes(layout.CopilotRuntime);

        var result = layout.Enroll("copilot");

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(head, layout.Head());
        Assert.Equal(runtime, File.ReadAllBytes(layout.CopilotRuntime));
        Assert.False(Directory.Exists(Path.GetDirectoryName(layout.TargetPath("codex"))));
        Assert.Equal(
            "Copilot mechanics.\n",
            InstructionSections.Parse(File.ReadAllText(layout.TargetPath("copilot")), true, true).Provider);
    }

    [Theory]
    [InlineData("codex")]
    [InlineData("copilot")]
    public void ConfirmedCloneCanEnrollWithoutRewritingCanonicalRepositoryPath(string provider)
    {
        using var layout = new EnrollmentLayout();
        if (provider == "copilot")
        {
            layout.InitializeCopilot();
        }

        layout.CommitAuthoredSources(provider);
        var pulled = Path.Combine(Path.GetDirectoryName(layout.Repository)!, "pulled-data");
        var secondHome = Path.Combine(Path.GetDirectoryName(layout.Repository)!,
            $"second-{provider}-home");
        CloneWithoutConversion(layout.Repository, pulled);
        Directory.CreateDirectory(secondHome);
        var canonicalRelativePath = provider == "codex"
            ? AecApplication.SourceRelativePath
            : AecApplication.CopilotSourceRelativePath;
        var canonicalPath = Path.Combine(pulled, canonicalRelativePath);
        var canonicalBefore = File.ReadAllBytes(canonicalPath);
        var headBefore = TestGit.Run(pulled, "rev-parse", "HEAD").Output.Trim();
        using var confirmation = new StringReader("yes\n");
        var attached = TestApplication.Run(confirmation, provider, "init", "--repo", pulled, "--home", secondHome);
        Assert.True(attached.ExitCode == 0, attached.Error);
        Assert.Equal(
            $"AEC was bound to {layout.Repository}, do you want to use {pulled} for this local setup? [yes/no]{Environment.NewLine}" +
            $"This machine is now bound to the AEC data repository at {pulled}.{Environment.NewLine}",
            attached.Output);
        var runtimePath = Path.Combine(secondHome, provider == "codex"
            ? "AGENTS.md" : "copilot-instructions.md");
        var runtimeBefore = File.ReadAllBytes(runtimePath);
        CommandResult EnrollPulled() => provider == "codex"
            ? TestApplication.Run("codex", "init", "--repo", pulled, "--home", secondHome,
                "--enroll-shared")
            : TestApplication.Run("copilot", "init", "--repo", pulled,
                "--home", secondHome, "--enroll-shared");

        var enrollment = EnrollPulled();

        Assert.True(enrollment.ExitCode == 0, enrollment.Error);
        Assert.Equal($"enrolled {layout.TargetRelativePath(provider)}{Environment.NewLine}",
            enrollment.Output);
        Assert.True(File.Exists(Path.Combine(pulled, layout.TargetRelativePath(provider))));
        Assert.Equal(canonicalBefore, File.ReadAllBytes(canonicalPath));
        Assert.Equal(runtimeBefore, File.ReadAllBytes(runtimePath));
        Assert.Equal(headBefore, TestGit.Run(pulled, "rev-parse", "HEAD").Output.Trim());

        var targetPath = Path.Combine(pulled, layout.TargetRelativePath(provider));
        var targetBefore = File.ReadAllBytes(targetPath);
        File.AppendAllText(canonicalPath, "Uncommitted canonical edit.\n");
        var dirtyEnrollment = EnrollPulled();
        Assert.Equal(1, dirtyEnrollment.ExitCode);
        Assert.Contains("changes outside the selected enrollment target",
            dirtyEnrollment.Error, StringComparison.Ordinal);
        Assert.Equal(targetBefore, File.ReadAllBytes(targetPath));
        Assert.Equal(runtimeBefore, File.ReadAllBytes(runtimePath));
    }

    [Fact]
    public void EnrollmentRejectsARealRuntimeBoundToAnotherCheckout()
    {
        using var layout = new EnrollmentLayout(seedHistory: false);
        var otherCheckout = Path.Combine(Path.GetDirectoryName(layout.Repository)!, "other-data");
        layout.WriteCodexRuntime(otherCheckout);

        var enrollment = layout.Enroll("codex");

        Assert.Equal(1, enrollment.ExitCode);
        Assert.Contains("not bound to the selected AEC repository", enrollment.Error,
            StringComparison.Ordinal);
        Assert.False(File.Exists(layout.TargetPath("codex")));
    }

    [Fact]
    public void MissingSourcesExplainTheSplitWithoutCreatingTargets()
    {
        using var layout = new EnrollmentLayout(seedHistory: false);
        layout.WriteCodexRuntime(layout.Repository);

        var result = layout.Enroll("codex");

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("Shared means every enrolled harness", result.Error, StringComparison.Ordinal);
        Assert.Contains("AEC will not split existing instructions automatically", result.Error,
            StringComparison.Ordinal);
        Assert.False(File.Exists(layout.PlatformSource));
        Assert.False(Directory.Exists(Path.GetDirectoryName(layout.TargetPath("codex"))));
    }

    [Theory]
    [InlineData("codex", false)]
    [InlineData("copilot", false)]
    [InlineData("codex", true)]
    public void FirstEnrollmentPreparesAnEmptyPolicyAndTarget(string provider, bool retryWithPolicyDraft)
    {
        using var layout = new EnrollmentLayout();
        if (provider == "copilot")
        {
            layout.InitializeCopilot();
        }
        layout.CommitAuthoredSources(provider, includePlatformPolicy: false);
        if (retryWithPolicyDraft)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(layout.PlatformSource)!);
            File.WriteAllBytes(layout.PlatformSource, []);
        }
        var head = layout.Head();
        var runtimePath = provider == "codex" ? layout.CodexRuntime : layout.CopilotRuntime;
        var runtime = File.ReadAllBytes(runtimePath);

        var result = layout.Enroll(provider);
        var repeated = layout.Enroll(provider);

        Assert.True(result.ExitCode == 0, result.Error);
        if (!retryWithPolicyDraft)
        {
            Assert.Contains($"created {layout.PlatformRelativePath}", result.Output, StringComparison.Ordinal);
        }
        Assert.Contains($"enrolled {layout.TargetRelativePath(provider)}", result.Output, StringComparison.Ordinal);
        Assert.Contains("Review and commit the platform policy and target", result.Output, StringComparison.Ordinal);
        Assert.Empty(File.ReadAllBytes(layout.PlatformSource));
        var sections = InstructionSections.Parse(File.ReadAllText(layout.TargetPath(provider)), true, true);
        Assert.Equal("Shared approval.\n", sections.Shared);
        Assert.NotNull(sections.Platform);
        Assert.Empty(sections.Platform);
        Assert.Equal(0, repeated.ExitCode);
        Assert.Equal($"unchanged{Environment.NewLine}", repeated.Output);
        Assert.Equal(head, layout.Head());
        Assert.Equal(runtime, File.ReadAllBytes(runtimePath));
        Assert.Empty(TestGit.Run(layout.Repository, "diff", "--cached", "--name-only").Output);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EnrollmentDoesNotRecreatePreviouslyCommittedPolicy(bool commitDeletion)
    {
        using var layout = new EnrollmentLayout();
        layout.CommitAuthoredSources("codex");
        File.Delete(layout.PlatformSource);
        if (commitDeletion)
        {
            GitProcess.RunRequired(layout.Repository, "Could not stage policy deletion",
                "add", "--update", "--", layout.PlatformRelativePath);
            GitProcess.RunRequired(layout.Repository, "Could not commit policy deletion",
                "commit", "-m", "Remove platform policy");
        }

        var result = layout.Enroll("codex");

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("policy.md", result.Error, StringComparison.Ordinal);
        Assert.False(File.Exists(layout.PlatformSource));
        Assert.False(File.Exists(layout.TargetPath("codex")));
    }

    [Fact]
    public void EnrollmentRequiresAStagedEmptyPolicyToBeCommitted()
    {
        using var layout = new EnrollmentLayout();
        layout.CommitAuthoredSources("codex", includePlatformPolicy: false);
        Directory.CreateDirectory(Path.GetDirectoryName(layout.PlatformSource)!);
        File.WriteAllBytes(layout.PlatformSource, []);
        GitProcess.RunRequired(layout.Repository, "Could not stage empty policy",
            "add", "--", layout.PlatformRelativePath);

        var result = layout.Enroll("codex");

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("Commit the staged platform policy", result.Error, StringComparison.Ordinal);
        Assert.False(File.Exists(layout.TargetPath("codex")));
    }

    [Fact]
    public void MissingProviderRuntimeStopsWithoutEnrollment()
    {
        using var layout = new EnrollmentLayout(seedHistory: false);

        var result = layout.Enroll("codex");

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("Provider runtime instructions does not exist", result.Error,
            StringComparison.Ordinal);
        Assert.False(File.Exists(layout.TargetPath("codex")));
    }

    [Fact]
    public void UncommittedSourceStopsBeforeTargetCreation()
    {
        using var layout = new EnrollmentLayout();
        layout.CommitAuthoredSources("codex");
        File.AppendAllText(layout.SharedSource, "Unreviewed edit.\n");

        var result = layout.Enroll("codex");

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("unstaged changes", result.Error, StringComparison.Ordinal);
        Assert.False(File.Exists(layout.TargetPath("codex")));
    }

    [Fact]
    public void UnrelatedRepositoryChangeStopsBeforeTargetCreation()
    {
        using var layout = new EnrollmentLayout();
        layout.CommitAuthoredSources("codex");
        File.WriteAllText(Path.Combine(layout.Repository, "other.txt"), "unrelated\n");

        var result = layout.Enroll("codex");

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("changes outside the selected enrollment target", result.Error,
            StringComparison.Ordinal);
        Assert.False(File.Exists(layout.TargetPath("codex")));
    }

    [Fact]
    public void ExistingDifferentTargetIsNeverOverwritten()
    {
        using var layout = new EnrollmentLayout();
        layout.CommitAuthoredSources("codex");
        Directory.CreateDirectory(Path.GetDirectoryName(layout.TargetPath("codex"))!);
        File.WriteAllText(layout.TargetPath("codex"), "personal target edit\n");

        var result = layout.Enroll("codex");

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("Enrolled target differs", result.Error, StringComparison.Ordinal);
        Assert.Equal("personal target edit\n", File.ReadAllText(layout.TargetPath("codex")));
    }

    private static void CloneWithoutConversion(string source, string destination)
    {
        // Clone does not inherit source-local config. Disable conversion before
        // checkout so a clean Windows clone also matches committed bytes exactly.
        var clone = TestGit.Run(Path.GetDirectoryName(source)!, "clone", "--quiet",
            "--config", "core.autocrlf=false", source, destination);
        Assert.True(clone.ExitCode == 0, clone.Error);
    }

    private sealed class EnrollmentLayout : IDisposable
    {
        private readonly string root;
        private readonly string platform = RenderCommand.CurrentPlatform();

        public EnrollmentLayout(bool seedHistory = true, bool createCodexHome = true)
        {
            root = Path.Combine(TestTemporaryDirectory.Root,
                "aec-enrollment-tests", Guid.NewGuid().ToString("N"));
            Repository = Path.Combine(root, "data");
            CodexHome = Path.Combine(root, "codex-home");
            CopilotHome = Path.Combine(root, "copilot-home");
            CodexRuntime = Path.Combine(CodexHome, "AGENTS.md");
            CopilotRuntime = Path.Combine(CopilotHome, "copilot-instructions.md");
            SharedSource = Path.Combine(Repository, "environment", "shared", "instructions.md");

            if (createCodexHome)
                Directory.CreateDirectory(CodexHome);
            Directory.CreateDirectory(Repository);
            if (seedHistory)
                TestGit.SeedInitializedCodexRepository(Repository, CodexHome,
                    "Personal Codex instructions.\n", "personality = \"none\"\n");
        }

        public string Repository { get; }
        public string CodexHome { get; }
        public string CopilotHome { get; }
        public string CodexRuntime { get; }
        public string CopilotRuntime { get; }
        public string SharedSource { get; }
        public string PlatformRelativePath => $"environment/platforms/{platform}/policy.md";
        public string PlatformSource => Path.Combine(Repository, PlatformRelativePath);
        public string OverlayPath(string provider) =>
            Path.Combine(Repository, "environment", "providers", provider, "overlay.md");

        public void WriteCodexRuntime(string repository) =>
            File.WriteAllBytes(CodexRuntime, AecInstructionBlock.Merge("Personal Codex instructions.\n"u8.ToArray(), repository));

        public void InitializeCopilot()
        {
            Directory.CreateDirectory(CopilotHome);
            var source = Path.Combine(Repository, AecApplication.CopilotSourceRelativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(source)!);
            var content = CopilotInstructionBlock.Merge("Personal Copilot instructions.\n"u8.ToArray(), Repository);
            File.WriteAllBytes(CopilotRuntime, content);
            File.WriteAllBytes(source, content);
            GitProcess.RunRequired(Repository, "Could not stage Copilot baseline", "add", "--", AecApplication.CopilotSourceRelativePath);
            GitProcess.RunRequired(Repository, "Could not commit Copilot baseline", "commit", "--quiet", "-m", "Fixture legacy Copilot enrollment");
        }

        public void CommitAuthoredSources(string provider, bool includePlatformPolicy = true)
        {
            var overlaySource = OverlayPath(provider);
            Directory.CreateDirectory(Path.GetDirectoryName(SharedSource)!);
            if (includePlatformPolicy)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(PlatformSource)!);
                File.WriteAllText(PlatformSource, "Local paths.\n");
            }
            Directory.CreateDirectory(Path.GetDirectoryName(overlaySource)!);
            File.WriteAllText(SharedSource, "Shared approval.\n");
            File.WriteAllText(overlaySource, provider == "codex"
                ? "Codex mechanics.\n" : "Copilot mechanics.\n");
            GitProcess.RunRequired(Repository, "Could not stage authored sources", "add", "--", "environment");
            GitProcess.RunRequired(Repository, "Could not commit authored sources", "commit", "-m",
                "Review authored sources");
        }

        public CommandResult Enroll(string provider) => provider == "codex"
            ? TestApplication.Run(
                "codex", "init", "--repo", Repository, "--home", CodexHome, "--enroll-shared")
            : TestApplication.Run(
                "copilot", "init", "--repo", Repository, "--home", CopilotHome,
                "--enroll-shared");

        public string Head() => GitProcess.RunRequired(
            Repository, "Could not read HEAD", "rev-parse", "HEAD").Output.Trim();

        public string TargetRelativePath(string provider) => provider == "codex"
            ? $"environment/targets/{platform}/codex/AGENTS.md"
            : $"environment/targets/{platform}/copilot/copilot-instructions.md";

        public string TargetPath(string provider) => Path.Combine(Repository, TargetRelativePath(provider));

        public void CommitSetupFiles(params string[] paths)
        {
            GitProcess.RunRequired(Repository, "Could not stage setup files", ["add", "--", .. paths]);
            GitProcess.RunRequired(Repository, "Could not commit setup files", "commit", "-m", "Review setup files");
        }

        public void Dispose()
        {
            TestDirectoryCleanup.Delete(root);
        }
    }
}
