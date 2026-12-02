namespace Aec.Tests;

[Collection(ProcessStateTestGroup.Name)]
public sealed class PersonalSkillCommandTests
{
    [Fact]
    public void AuditReportsInstalledSkillDependenciesOncePerHarnessWithoutWriting()
    {
        using var layout = new Layout();
        layout.WriteCanonical("daily-update", "[Shared](../CONVENTIONS.md)");
        layout.WriteCanonical("jira-query", "[Shared](../../skills/CONVENTIONS.md#jira)");
        layout.Commit("Enroll skills", "environment/skills");
        foreach (var home in new[] { layout.CodexHome, layout.CopilotHome })
        {
            WriteRuntime(home, "daily-update", """
                [Shared](../CONVENTIONS.md) [Again](../CONVENTIONS.md)
                [Bundled](scripts/example.py) [Website](https://example.com) [Anchor](#setup)
                """);
            WriteRuntime(home, "jira-query", "[Shared](../../skills/CONVENTIONS.md#jira)");
            WriteRuntime(home, "unrelated", "[Ignored](../ignored.md)");
        }

        var codex = Path.Combine(RuntimeSkills(layout.CodexHome), "CONVENTIONS.md");
        var copilot = Path.Combine(RuntimeSkills(layout.CopilotHome), "CONVENTIONS.md");
        File.WriteAllText(copilot, "local Jira configuration");
        var before = SnapshotFiles(layout.CodexHome, layout.CopilotHome);
        var head = layout.Head();
        var gitStatus = layout.GitStatus();

        var result = layout.Run("audit");

        Assert.Equal(1, result.ExitCode);
        Assert.Empty(result.Error);
        Assert.Equal(new[]
        {
            $"  missing: {codex} (daily-update, jira-query)",
            $"  present: {copilot} (daily-update, jira-query)"
        }, result.Output.Split(Environment.NewLine)
            .Where(line => line.StartsWith("  ", StringComparison.Ordinal)));
        Assert.DoesNotContain("local Jira configuration", result.Output, StringComparison.Ordinal);
        AssertSameFiles(before, layout.CodexHome, layout.CopilotHome);
        Assert.Equal(head, layout.Head());
        Assert.Equal(gitStatus, layout.GitStatus());

        File.CreateSymbolicLink(codex, copilot);
        AssertSuccess(layout.Run("audit"));
        File.Delete(copilot);
        var dangling = layout.Run("audit");
        Assert.Equal(1, dangling.ExitCode);
        Assert.Contains($"missing: {codex}", dangling.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void AuditReportsMissingInstallationsAndHarnessRoots()
    {
        using var layout = new Layout();
        layout.WriteCanonical("daily-update", "[Shared](../CONVENTIONS.md)");
        layout.Commit("Enroll a skill", "environment/skills");
        Directory.Delete(RuntimeSkills(layout.CopilotHome));

        var result = layout.Run("audit");

        Assert.Equal(1, result.ExitCode);
        Assert.Empty(result.Error);
        Assert.Contains("missing installation: daily-update", result.Output, StringComparison.Ordinal);
        Assert.Contains("Skipping Copilot: skills directory does not exist", result.Output, StringComparison.Ordinal);
        Assert.False(Directory.Exists(RuntimeSkills(layout.CopilotHome)));
    }

    [Fact]
    public void BackupAndApplyRoundTripUsesOnlyCommittedSkills()
    {
        using var layout = new Layout();
        layout.WriteCanonical("archived", "Available only in Git.");
        layout.Commit("Record an archived skill", "environment/skills/archived");
        var originalHead = layout.Head();
        var originalArchived = File.ReadAllBytes(layout.CanonicalFile("archived"));
        WriteRuntime(layout.CodexHome, "codex-example", "Captured from Codex.");
        WriteRuntime(layout.CopilotHome, "copilot-example", "Captured from Copilot.");
        WriteRuntime(layout.CodexHome, "aec", "Bundled Codex skill.");
        WriteRuntime(layout.CopilotHome, "aec", "Bundled Copilot skill.");
        WriteSkill(Path.Combine(layout.CopilotHome, ".github", "skills"),
            "project-example", "Project skill.");
        byte[] exampleBytes = [0x00, 0xa5, 0xff];
        var exampleFile = Path.Combine("references", "example.bin");
        WriteFile(RuntimeFile(layout.CodexHome, "codex-example", exampleFile), exampleBytes);
        var runtimeBeforeBackup = SnapshotFiles(layout.CodexHome, layout.CopilotHome);

        AssertSuccess(layout.Run("backup"));

        Assert.Equal(originalHead, layout.Head());
        Assert.Empty(layout.Git("diff", "--cached", "--name-only"));
        Assert.Equal(originalArchived, File.ReadAllBytes(layout.CanonicalFile("archived")));
        Assert.Contains("Captured from Codex.", File.ReadAllText(layout.CanonicalFile("codex-example")),
            StringComparison.Ordinal);
        Assert.Contains("Captured from Copilot.", File.ReadAllText(layout.CanonicalFile("copilot-example")),
            StringComparison.Ordinal);
        Assert.Equal(exampleBytes, File.ReadAllBytes(layout.CanonicalFile("codex-example", exampleFile)));
        Assert.False(Directory.Exists(Path.GetDirectoryName(layout.CanonicalFile("aec"))));
        Assert.False(Directory.Exists(Path.GetDirectoryName(layout.CanonicalFile("project-example"))));
        AssertSameFiles(runtimeBeforeBackup, layout.CodexHome, layout.CopilotHome);

        layout.Commit("Review captured skills", "environment/skills/codex-example", "environment/skills/copilot-example");
        var reviewedHead = layout.Head();
        var committedCodexSkill = File.ReadAllText(layout.CanonicalFile("codex-example"));
        File.AppendAllText(layout.CanonicalFile("codex-example"), "Uncommitted tracked edit.\n");
        layout.Git("add", "--", "environment/skills/codex-example/SKILL.md");
        WriteFile(layout.CanonicalFile("codex-example", "untracked.txt"), [0x01]);
        layout.WriteCanonical("untracked-skill", "Uncommitted new skill.");
        var dirtyStatus = layout.GitStatus();
        Directory.Delete(Path.GetDirectoryName(RuntimeFile(layout.CodexHome, "codex-example"))!,
            recursive: true);
        Directory.Delete(Path.GetDirectoryName(RuntimeFile(layout.CopilotHome, "copilot-example"))!,
            recursive: true);
        var unrelatedFiles = SnapshotFiles(layout.CodexHome, layout.CopilotHome);

        AssertSuccess(layout.Run("apply"));

        foreach (var home in new[] { layout.CodexHome, layout.CopilotHome })
        {
            var deployed = File.ReadAllText(RuntimeFile(home, "codex-example"));
            Assert.Contains("Captured from Codex.", deployed, StringComparison.Ordinal);
            Assert.DoesNotContain("Uncommitted tracked edit.", deployed, StringComparison.Ordinal);
            Assert.Contains("Captured from Copilot.", File.ReadAllText(RuntimeFile(home, "copilot-example")),
                StringComparison.Ordinal);
            Assert.Contains("Available only in Git.", File.ReadAllText(RuntimeFile(home, "archived")),
                StringComparison.Ordinal);
            Assert.Equal(exampleBytes, File.ReadAllBytes(RuntimeFile(home, "codex-example", exampleFile)));
            Assert.False(File.Exists(RuntimeFile(home, "codex-example", "untracked.txt")));
            Assert.False(Directory.Exists(Path.GetDirectoryName(RuntimeFile(home, "untracked-skill"))));
        }
        foreach (var (path, bytes) in unrelatedFiles)
        {
            Assert.Equal(bytes, File.ReadAllBytes(path));
        }

        var deployedFiles = SnapshotFiles(layout.CodexHome, layout.CopilotHome);
        var repeated = layout.Run("apply");
        AssertSuccess(repeated);
        Assert.Equal("unchanged", repeated.Output.Trim());
        AssertSameFiles(deployedFiles, layout.CodexHome, layout.CopilotHome);
        Assert.Equal(reviewedHead, layout.Head());
        Assert.Equal(dirtyStatus, layout.GitStatus());
        Assert.Equal(committedCodexSkill + "Uncommitted tracked edit.\n",
            File.ReadAllText(layout.CanonicalFile("codex-example")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BackupAndApplyUseAnExistingSkillsRootWithoutABundledSkill(bool skipCodex)
    {
        using var layout = new Layout();
        var (availableHome, skippedHome, skippedHarness) = skipCodex
            ? (layout.CopilotHome, layout.CodexHome, "Codex")
            : (layout.CodexHome, layout.CopilotHome, "Copilot");
        var skippedRoot = RuntimeSkills(skippedHome);
        Directory.Delete(skippedRoot);
        WriteRuntime(availableHome, "greeting", "Only in the available home.");
        layout.WriteCanonical("archived", "Available only in Git.");
        layout.Commit("Review archived skill", "environment/skills/archived");

        var backup = layout.Run("backup");

        AssertSuccess(backup);
        Assert.Contains($"Skipping {skippedHarness}: skills directory does not exist: {skippedRoot}",
            backup.Output, StringComparison.Ordinal);
        Assert.Contains("Only in the available home.", File.ReadAllText(layout.CanonicalFile("greeting")),
            StringComparison.Ordinal);
        Assert.True(Directory.Exists(skippedHome));
        Assert.False(Directory.Exists(skippedRoot));
        layout.Commit("Review greeting", "environment/skills/greeting");

        var apply = layout.Run("apply");

        AssertSuccess(apply);
        Assert.Contains($"Skipping {skippedHarness}: skills directory does not exist: {skippedRoot}",
            apply.Output, StringComparison.Ordinal);
        Assert.Contains("Available only in Git.", File.ReadAllText(RuntimeFile(availableHome, "archived")),
            StringComparison.Ordinal);
        Assert.Contains("Only in the available home.", File.ReadAllText(RuntimeFile(availableHome, "greeting")),
            StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(RuntimeSkills(availableHome), "aec")));
        Assert.False(Directory.Exists(skippedRoot));
        Assert.Empty(layout.GitStatus());
    }

    [Fact]
    public void BackupAndApplyReportUnchangedWhenBothSkillsRootsAreAbsent()
    {
        using var layout = new Layout();
        var codexRoot = RuntimeSkills(layout.CodexHome);
        var copilotRoot = RuntimeSkills(layout.CopilotHome);
        Directory.Delete(codexRoot);
        Directory.Delete(layout.CopilotHome, recursive: true);
        layout.WriteCanonical("greeting", "Committed greeting.");
        layout.Commit("Review greeting", "environment/skills/greeting");

        foreach (var command in new[] { "backup", "apply" })
        {
            var skipped = layout.Run(command);

            AssertSuccess(skipped);
            Assert.Contains($"Skipping Codex: skills directory does not exist: {codexRoot}",
                skipped.Output, StringComparison.Ordinal);
            Assert.Contains($"Skipping Copilot: skills directory does not exist: {copilotRoot}",
                skipped.Output, StringComparison.Ordinal);
            Assert.EndsWith("unchanged", skipped.Output.TrimEnd(), StringComparison.Ordinal);
            Assert.True(Directory.Exists(layout.CodexHome));
            Assert.False(Directory.Exists(codexRoot));
            Assert.False(Directory.Exists(layout.CopilotHome));
            Assert.Empty(layout.GitStatus());
        }
    }

    [Fact]
    public void BackupResolvesEveryDuplicateBeforeWritingAndKeepsTheChosenCopies()
    {
        using var layout = new Layout();
        foreach (var home in new[] { layout.CodexHome, layout.CopilotHome })
        {
            var source = home == layout.CodexHome ? "Codex" : "Copilot";
            WriteRuntime(home, "first", $"First copy from {source}.");
            WriteRuntime(home, "second", $"Second copy from {source}.");
        }
        WriteRuntime(layout.CodexHome, "before-first", "Only in Codex.");
        var head = layout.Head();

        var blocked = layout.Run("backup", "copilot\n");

        Assert.Equal(1, blocked.ExitCode);
        AssertPromptPaths(layout, blocked.Output, "first", "second");
        Assert.False(Directory.Exists(Path.Combine(layout.Repository, "environment", "skills")));
        Assert.Equal(head, layout.Head());
        Assert.Empty(layout.GitStatus());

        var chosen = layout.Run("backup", "copilot\ncodex\n");

        AssertSuccess(chosen);
        AssertPromptPaths(layout, chosen.Output, "first", "second");
        Assert.Contains("First copy from Copilot.", File.ReadAllText(layout.CanonicalFile("first")),
            StringComparison.Ordinal);
        Assert.Contains("Second copy from Codex.", File.ReadAllText(layout.CanonicalFile("second")),
            StringComparison.Ordinal);
        Assert.Contains("Only in Codex.", File.ReadAllText(layout.CanonicalFile("before-first")),
            StringComparison.Ordinal);
        Assert.Equal(head, layout.Head());
    }

    [Fact]
    public void BackupSkipsMatchingCommittedCopiesAndAsksAgainAfterDrift()
    {
        using var layout = new Layout();
        WriteRuntime(layout.CodexHome, "greeting", "Version reviewed in Git.");
        AssertSuccess(layout.Run("backup"));
        layout.Commit("Review greeting", "environment/skills/greeting");
        var committed = File.ReadAllBytes(layout.CanonicalFile("greeting"));
        var head = layout.Head();
        AssertSuccess(layout.Run("apply", "yes\n"));

        AssertSuccess(layout.Run("backup"));
        Assert.Empty(layout.GitStatus());

        WriteRuntime(layout.CopilotHome, "greeting", "New Copilot wording.");
        var blocked = layout.Run("backup");
        Assert.Equal(1, blocked.ExitCode);
        AssertPromptPaths(layout, blocked.Output, "greeting");
        Assert.Equal(committed, File.ReadAllBytes(layout.CanonicalFile("greeting")));
        Assert.Empty(layout.GitStatus());

        var chosen = layout.Run("backup", "copilot\n");

        AssertSuccess(chosen);
        AssertPromptPaths(layout, chosen.Output, "greeting");
        Assert.Contains("New Copilot wording.", File.ReadAllText(layout.CanonicalFile("greeting")),
            StringComparison.Ordinal);
        Assert.Equal(head, layout.Head());
    }

    [Fact]
    public void ApplyChecksBothHomesBeforeAskingOnceAndPreservesUnrelatedFiles()
    {
        using var layout = new Layout();
        WriteRuntime(layout.CodexHome, "greeting", "Committed greeting.");
        AssertSuccess(layout.Run("backup"));
        layout.WriteCanonical("new-skill", "Committed new skill.");
        layout.Commit("Review skills", "environment/skills/greeting", "environment/skills/new-skill");
        var head = layout.Head();
        WriteRuntime(layout.CodexHome, "greeting", "Local Codex greeting.");
        WriteRuntime(layout.CopilotHome, "greeting", "Local Copilot greeting.");
        WriteRuntime(layout.CodexHome, "unrelated", "Unrelated Codex skill.");
        WriteRuntime(layout.CopilotHome, "unrelated", "Unrelated Copilot skill.");
        var codexConfig = Path.Combine(layout.CodexHome, "config.toml");
        var copilotConfig = Path.Combine(layout.CopilotHome, "config.json");
        File.WriteAllText(codexConfig, "personality = \"friendly\"\n");
        File.WriteAllText(copilotConfig, "{}\n");
        var runtimeBefore = SnapshotFiles(layout.CodexHome, layout.CopilotHome);

        foreach (var answer in new[] { "no\n", string.Empty })
        {
            var cancelled = layout.Run("apply", answer);
            if (answer.Length == 0)
            {
                Assert.Equal(1, cancelled.ExitCode);
            }
            AssertPromptPaths(layout, cancelled.Output, "greeting");
            AssertSameFiles(runtimeBefore, layout.CodexHome, layout.CopilotHome);
            Assert.False(Directory.Exists(Path.GetDirectoryName(RuntimeFile(layout.CodexHome, "new-skill"))));
            Assert.False(Directory.Exists(Path.GetDirectoryName(RuntimeFile(layout.CopilotHome, "new-skill"))));
            Assert.Equal(head, layout.Head());
            Assert.Empty(layout.GitStatus());
        }

        var confirmations = 0;
        var applied = layout.Run("apply", "yes\n", output =>
        {
            confirmations++;
            AssertPromptPaths(layout, output, "greeting");
            AssertSameFiles(runtimeBefore, layout.CodexHome, layout.CopilotHome);
            Assert.False(Directory.Exists(Path.GetDirectoryName(RuntimeFile(layout.CodexHome, "new-skill"))));
            Assert.False(Directory.Exists(Path.GetDirectoryName(RuntimeFile(layout.CopilotHome, "new-skill"))));
        });

        AssertSuccess(applied);
        Assert.Equal(1, confirmations);
        var replacements = new[]
        {
            RuntimeFile(layout.CodexHome, "greeting"),
            RuntimeFile(layout.CopilotHome, "greeting")
        };
        foreach (var replacement in replacements)
        {
            Assert.Contains("Committed greeting.", File.ReadAllText(replacement), StringComparison.Ordinal);
        }
        foreach (var home in new[] { layout.CodexHome, layout.CopilotHome })
        {
            Assert.Contains("Committed new skill.", File.ReadAllText(RuntimeFile(home, "new-skill")),
                StringComparison.Ordinal);
        }
        foreach (var (path, bytes) in runtimeBefore.Where(file => !replacements.Contains(file.Key)))
        {
            Assert.Equal(bytes, File.ReadAllBytes(path));
        }
        Assert.Equal(head, layout.Head());
        Assert.Empty(layout.GitStatus());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ApplyRejectsBlockedSecondDestinationBeforeRequestingConfirmation(bool useLink)
    {
        if (useLink && OperatingSystem.IsWindows())
        {
            return;
        }

        using var layout = new Layout();
        layout.WriteCanonical("greeting", "Committed greeting.");
        layout.Commit("Review greeting", "environment/skills/greeting");
        WriteRuntime(layout.CodexHome, "greeting", "Local Codex greeting.");
        var codexBefore = SnapshotFiles(layout.CodexHome);
        var copilotSkills = RuntimeSkills(layout.CopilotHome);
        var blockedPath = Path.Combine(copilotSkills, "greeting");
        var referent = Path.Combine(layout.CopilotHome, "unrelated");
        if (useLink)
        {
            Directory.CreateDirectory(referent);
            Directory.CreateSymbolicLink(blockedPath, referent);
        }
        var untouched = useLink ? Path.Combine(referent, "untouched.txt") : blockedPath;
        File.WriteAllText(untouched, "Leave this where it is.\n");
        var read = false;

        var blocked = layout.Run("apply", "yes\n", _ => read = true);

        Assert.Equal(1, blocked.ExitCode);
        Assert.Contains(blockedPath, blocked.Error, StringComparison.Ordinal);
        Assert.False(read);
        AssertSameFiles(codexBefore, layout.CodexHome);
        if (useLink)
        {
            Assert.Equal(referent, new DirectoryInfo(blockedPath).LinkTarget);
            Assert.Single(Directory.EnumerateFileSystemEntries(referent));
        }
        Assert.Equal("Leave this where it is.\n", File.ReadAllText(untouched));
        Assert.Single(Directory.EnumerateFileSystemEntries(copilotSkills));
        Assert.Empty(layout.GitStatus());
    }

    [Fact]
    public void ApplyRefusesToReplaceASkillWhoseManifestDeclaresADifferentName()
    {
        using var layout = new Layout();
        layout.WriteCanonical("greeting", "Committed greeting.");
        layout.Commit("Review greeting", "environment/skills/greeting");
        WriteRuntime(layout.CodexHome, "greeting", "Local Codex greeting.");
        WriteRuntime(layout.CopilotHome, "other-skill", "Unrelated Copilot content.");
        Directory.Move(Path.GetDirectoryName(RuntimeFile(layout.CopilotHome, "other-skill"))!,
            Path.GetDirectoryName(RuntimeFile(layout.CopilotHome, "greeting"))!);
        var runtimeBefore = SnapshotFiles(layout.CodexHome, layout.CopilotHome);
        var read = false;

        var blocked = layout.Run("apply", "yes\n", _ => read = true);

        Assert.Equal(1, blocked.ExitCode);
        Assert.False(read);
        Assert.Contains("SKILL.md with the same name", blocked.Error, StringComparison.Ordinal);
        AssertSameFiles(runtimeBefore, layout.CodexHome, layout.CopilotHome);
        Assert.Empty(layout.GitStatus());
    }

    [Fact]
    public void ApplyPreservesPreviousFilesFromAnInterruptedSkillOperation()
    {
        using var layout = new Layout();
        layout.WriteCanonical("greeting", "Committed greeting.");
        layout.Commit("Review greeting", "environment/skills/greeting");
        WriteRuntime(layout.CodexHome, "greeting", "Local Codex greeting.");
        WriteRuntime(layout.CopilotHome, "greeting", "Saved Copilot greeting.");
        var stage = Path.Combine(RuntimeSkills(layout.CopilotHome), ".aec-skills-greeting-0123456789abcdef0123456789abcdef");
        Directory.CreateDirectory(stage);
        Directory.Move(Path.GetDirectoryName(RuntimeFile(layout.CopilotHome, "greeting"))!,
            Path.Combine(stage, "previous"));
        var runtimeBefore = SnapshotFiles(layout.CodexHome, layout.CopilotHome);
        var read = false;

        var blocked = layout.Run("apply", "yes\n", _ => read = true);

        Assert.Equal(1, blocked.ExitCode);
        Assert.False(read);
        Assert.Contains(stage, blocked.Error, StringComparison.Ordinal);
        AssertSameFiles(runtimeBefore, layout.CodexHome, layout.CopilotHome);
        Assert.Empty(layout.GitStatus());
    }

    private static void AssertSuccess(CommandResult result) =>
        Assert.True(result.ExitCode == 0, result.Output + result.Error);

    private static void AssertPromptPaths(Layout layout, string output, params string[] skills)
    {
        foreach (var skill in skills)
        {
            Assert.Contains(Path.GetDirectoryName(RuntimeFile(layout.CodexHome, skill))!, output,
                StringComparison.Ordinal);
            Assert.Contains(Path.GetDirectoryName(RuntimeFile(layout.CopilotHome, skill))!, output,
                StringComparison.Ordinal);
        }
    }

    private static Dictionary<string, byte[]> SnapshotFiles(params string[] roots) => roots
        .SelectMany(root => Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        .ToDictionary(path => path, File.ReadAllBytes);

    private static void AssertSameFiles(Dictionary<string, byte[]> expected, params string[] roots)
    {
        var actual = SnapshotFiles(roots);
        Assert.Equal(expected.Keys.Order(StringComparer.Ordinal), actual.Keys.Order(StringComparer.Ordinal));
        foreach (var (path, bytes) in expected)
        {
            Assert.Equal(bytes, actual[path]);
        }
    }

    private static string RuntimeSkills(string home) => Path.Combine(home, "skills");

    private static string RuntimeFile(string home, string name, string file = "SKILL.md") =>
        Path.Combine(RuntimeSkills(home), name, file);

    private static void WriteRuntime(string home, string name, string body) =>
        WriteSkill(RuntimeSkills(home), name, body);

    private static void WriteSkill(string directory, string name, string body)
    {
        var skill = Path.Combine(directory, name);
        Directory.CreateDirectory(skill);
        File.WriteAllText(Path.Combine(skill, "SKILL.md"),
            $"---\nname: {name}\ndescription: Example skill used by the AEC tests.\n---\n\n{body}\n");
    }

    private static void WriteFile(string path, byte[] content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
    }

    private sealed class InspectingReader(string answers, Action inspect) : StringReader(answers)
    {
        public override string? ReadLine()
        {
            inspect();
            return base.ReadLine();
        }
    }

    private sealed class Layout : IDisposable
    {
        private readonly string root = Path.Combine(TestTemporaryDirectory.Root,
            "aec-personal-skill-command-tests", Guid.NewGuid().ToString("N"));
        private readonly string? previousCodex = Environment.GetEnvironmentVariable("CODEX_HOME");
        private readonly string? previousCopilot = Environment.GetEnvironmentVariable("COPILOT_HOME");

        public Layout()
        {
            Repository = Path.Combine(root, "data repository");
            CodexHome = Path.Combine(root, "codex home");
            CopilotHome = Path.Combine(root, "copilot home");
            Directory.CreateDirectory(Repository);
            Directory.CreateDirectory(RuntimeSkills(CodexHome));
            Directory.CreateDirectory(RuntimeSkills(CopilotHome));
            Git("init", "--quiet", "--template=", "--initial-branch=main");
            Git("config", "--local", "core.autocrlf", "false");
            File.WriteAllText(Path.Combine(Repository, "README.md"), "AEC fixture.\n");
            Commit("Initialize AEC data repository fixture", "README.md");
            Environment.SetEnvironmentVariable("CODEX_HOME", CodexHome);
            Environment.SetEnvironmentVariable("COPILOT_HOME", CopilotHome);
        }

        public string Repository { get; }
        public string CodexHome { get; }
        public string CopilotHome { get; }

        public string CanonicalFile(string name, string file = "SKILL.md") =>
            Path.Combine(Repository, "environment", "skills", name, file);

        public void WriteCanonical(string name, string body) =>
            WriteSkill(Path.Combine(Repository, "environment", "skills"), name, body);

        public CommandResult Run(string command, string answers = "", Action<string>? beforeRead = null)
        {
            using var output = new StringWriter();
            using var error = new StringWriter();
            using var input = beforeRead is null
                ? new StringReader(answers)
                : new InspectingReader(answers, () => beforeRead(output.ToString()));
            var exitCode = AecApplication.Run(["skills", command, "--repo", Repository], input, output, error);
            return new CommandResult(exitCode, output.ToString(), error.ToString());
        }

        public void Commit(string message, params string[] paths)
        {
            Git(["add", "--", .. paths]);
            Git("commit", "--quiet", "--message", message);
        }

        public string Head() => Git("rev-parse", "HEAD").Trim();
        public string GitStatus() => Git("status", "--porcelain", "--untracked-files=all");

        public string Git(params string[] args) =>
            GitProcess.RunRequired(Repository, "Personal skill fixture Git operation failed", args).Output;

        public void Dispose()
        {
            Environment.SetEnvironmentVariable("CODEX_HOME", previousCodex);
            Environment.SetEnvironmentVariable("COPILOT_HOME", previousCopilot);
            TestDirectoryCleanup.Delete(root);
        }
    }
}
