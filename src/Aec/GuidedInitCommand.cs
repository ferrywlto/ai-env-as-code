namespace Aec;

internal static class GuidedInitCommand
{
    private const string SharedSource = "environment/shared/instructions.md";

    public static int Run(string repository, TextReader input, TextWriter output, TextWriter warning)
    {
        AecApplication.EnsureNoLinksInExistingPath(repository, "Repository path");
        if (!File.Exists(repository) &&
            (!Directory.Exists(repository) || !Directory.EnumerateFileSystemEntries(repository).Any()))
        {
            throw new InvalidOperationException(
                "Guided init requires an existing AEC data repository. Use `aec codex init` to bootstrap an empty data directory.");
        }

        AecApplication.EnsureRealDirectory(repository, "Repository");
        GitRepository.ValidateRepositoryRoot(repository);
        var head = GitRepository.ResolveHeadCommit(repository);
        var platform = RenderCommand.CurrentPlatform();
        var policy = $"environment/platforms/{platform}/policy.md";
        var codexHome = AecApplication.ResolveCodexHome(null);
        var copilotHome = AecApplication.ResolveCopilotHome(null);
        var harnesses = new[]
        {
            new Harness(AecIdentifiers.Codex, codexHome, AecApplication.SourceRelativePath, "AGENTS.md"),
            new Harness(AecIdentifiers.Copilot, copilotHome, AecApplication.CopilotSourceRelativePath,
                "copilot-instructions.md")
        };
        foreach (var harness in harnesses)
        {
            AecApplication.EnsureNoLinksInExistingPath(harness.Home, $"{harness.Provider} home path");
        }

        var installed = harnesses.Where(harness => Directory.Exists(harness.Home)).ToArray();
        var pending = installed
            .SelectMany(harness => new[] { harness.Baseline, harness.Overlay, harness.Target(platform) })
            .Append(SharedSource)
            .Append(policy)
            .Where(path => !IsCommitted(repository, head, path) &&
                GitRepository.ReadPorcelainStatus(repository, "Git could not inspect pending setup files", path).Length != 0)
            .ToArray();
        var validatedHead = InitCommand.ValidateCompletedRepositoryForEnrollment(repository, pending);
        EnsureHead(head, validatedHead);

        foreach (var harness in harnesses)
        {
            output.WriteLine(Directory.Exists(harness.Home)
                ? $"{harness.Provider}: found {harness.Home}"
                : $"{harness.Provider}: skipped (home not found at {harness.Home})");
        }

        if (pending.Length != 0)
        {
            WriteReviewStep(pending, output);
            return 0;
        }

        var enrolled = installed.Where(harness =>
            CommittedTargetValidator.IsEnrolled(repository, head, platform, harness.Provider)).ToArray();
        foreach (var harness in enrolled)
        {
            EnsureHead(head, GitRepository.ResolveHeadCommit(repository));
            output.WriteLine($"{harness.Provider}: attaching committed target");
            var result = Attach(repository, harness, input, output, warning);
            if (result != 0)
            {
                output.WriteLine($"{harness.Provider}: attachment declined. Setup stopped.");
                return result;
            }
        }

        foreach (var harness in installed.Except(enrolled))
        {
            output.WriteLine($"{harness.Provider}: enroll this harness for {platform}? [yes/no]");
            output.Flush();
            var answer = input.ReadLine();
            if (answer is null)
            {
                output.WriteLine($"{harness.Provider}: setup stopped at end of input. Rerun aec init to continue.");
                return 1;
            }

            if (!string.Equals(answer.Trim(), "yes", StringComparison.OrdinalIgnoreCase))
            {
                output.WriteLine($"{harness.Provider}: enrollment skipped");
                continue;
            }

            EnsureHead(head, GitRepository.ResolveHeadCommit(repository));
            var result = Attach(repository, harness, input, output, warning);
            if (result != 0)
            {
                output.WriteLine($"{harness.Provider}: attachment declined. Setup stopped.");
                return result;
            }

            var required = new[] { harness.Baseline, SharedSource, harness.Overlay }
                .Where(path => !IsCommitted(repository, head, path)).ToArray();
            if (required.Length != 0)
            {
                output.WriteLine("Provide any missing shared instructions or provider overlay before reviewing.");
                WriteReviewStep(required, output);
                return 0;
            }

            output.WriteLine($"{harness.Provider}: preparing portable enrollment");
            SharedEnrollmentCommand.Run(repository, harness.Provider, harness.Home, output);
            var files = IsCommitted(repository, head, policy)
                ? new[] { harness.Target(platform) }
                : new[] { policy, harness.Target(platform) };
            WriteReviewStep(files, output);
            return 0;
        }

        return 0;
    }

    private static int Attach(string repository, Harness harness, TextReader input, TextWriter output, TextWriter warning)
    {
        var other = harness.Provider == AecIdentifiers.Codex ? AecIdentifiers.Copilot : AecIdentifiers.Codex;
        AecApplication.EnsureOtherImplicitHarnessUsesRepository(repository, other);
        return harness.Provider == AecIdentifiers.Codex
            ? InitCommand.Run(repository, harness.Home, input, output, warning)
            : CopilotInitCommand.Run(repository, harness.Home, input, output);
    }

    private static bool IsCommitted(string repository, string head, string path) =>
        string.Equals(GitRepository.ReadNullDelimitedTreePathMatches(repository, head, path,
            "Git could not inspect setup files"), path + '\0', StringComparison.Ordinal);

    private static void EnsureHead(string expected, string actual)
    {
        if (!string.Equals(expected, actual, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Repository HEAD changed during setup. Rerun aec init.");
        }
    }

    private static void WriteReviewStep(string[] paths, TextWriter output)
    {
        output.WriteLine("Setup paused for review. Review and commit these files before rerunning aec init:");
        foreach (var path in paths)
        {
            output.WriteLine($"  {path}");
        }
    }

    private sealed record Harness(string Provider, string Home, string Baseline, string FileName)
    {
        public string Overlay => $"environment/providers/{Provider}/overlay.md";
        public string Target(string platform) => $"environment/targets/{platform}/{Provider}/{FileName}";
    }
}
