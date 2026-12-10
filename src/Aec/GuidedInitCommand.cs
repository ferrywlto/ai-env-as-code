using System.Text;

namespace Aec;

internal static class GuidedInitCommand
{
    private const string SharedSource = "environment/shared/instructions.md";
    private const string DraftProvidersKey = "aec.guidedInitProviders";
    private const string DraftSkillsCapturedKey = "aec.guidedInitSkillsCaptured";
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static int Run(string repository, TextReader input, TextWriter output, TextWriter warning)
    {
        AecApplication.EnsureNoLinksInExistingPath(repository, "Repository path");
        AecApplication.EnsureRealDirectory(repository, "Repository");
        var isEmpty = !Directory.EnumerateFileSystemEntries(repository).Any();
        if (!isEmpty)
        {
            GitRepository.ValidateRepositoryRoot(repository);
        }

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
        if (isEmpty)
        {
            ReportHarnesses(harnesses, output);
            var selected = new List<Harness>();
            foreach (var harness in installed)
            {
                var answer = AskToEnroll(harness, platform, input, output);
                if (answer is null)
                {
                    return 1;
                }

                if (answer.Value)
                {
                    selected.Add(harness);
                }
            }

            if (selected.Count != 0)
            {
                var draftHarnesses = selected.ToArray();
                var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
                CaptureDraftSkills(repository, draftHarnesses, input, output,
                    () => files = PrepareDraft(repository, draftHarnesses, platform, policy, isEmpty: true));
                WriteDraftReview(files.Keys.Concat(PersonalSkillsCommand.ReadSetupDraft(repository).Keys), output);
                output.WriteLine("Rerun aec init to regenerate the targets and approve setup.");
            }

            return 0;
        }

        var headState = GitRepository.InspectOptionalHeadCommit(repository, ignoreReplacementObjects: true);
        if (ReadDraftProviders(repository, harnesses) is { } draftProviders)
        {
            if (headState.ExitCode == 1)
            {
                return ReviewAndFinish(repository, draftProviders, platform, policy, input, output, warning);
            }

            var setupCommit = GitRepository.ResolveHeadCommit(repository);
            if (!GuidedInitializationHistory.IsGuidedRepository(repository, setupCommit))
            {
                throw new InvalidOperationException("Guided setup has an unexpected commit. Inspect the repository before retrying.");
            }

            return FinishSetup(repository, draftProviders, platform, setupCommit, input, output, warning);
        }

        var head = GitRepository.ResolveHeadCommit(repository);
        var guided = GuidedInitializationHistory.IsGuidedRepository(repository, head);
        var pending = installed
            .SelectMany(harness => harness.BaselinePaths.Append(harness.Overlay).Append(harness.Target(platform)))
            .Append(SharedSource)
            .Append(policy)
            .Where(path => !IsCommitted(repository, head, path) &&
                GitRepository.ReadPorcelainStatus(repository, "Git could not inspect pending setup files", path).Length != 0)
            .ToArray();
        var validatedHead = InitCommand.ValidateCompletedRepositoryForEnrollment(repository, pending);
        EnsureHead(head, validatedHead);

        ReportHarnesses(harnesses, output);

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
            var result = Attach(repository, harness, input, output, warning, checkOtherHarness: !guided);
            if (result != 0)
            {
                output.WriteLine($"{harness.Provider}: attachment declined. Setup stopped.");
                return result;
            }
        }

        foreach (var harness in installed.Except(enrolled))
        {
            var answer = AskToEnroll(harness, platform, input, output);
            if (answer is null)
            {
                return 1;
            }

            if (!answer.Value)
            {
                continue;
            }

            EnsureHead(head, GitRepository.ResolveHeadCommit(repository));
            if (guided && harness.BaselinePaths.Any(path => !IsCommitted(repository, head, path)))
            {
                var baselines = PrepareBaseline(repository, harness);
                EnsureHead(head, GitRepository.ResolveHeadCommit(repository));
                WriteDraftFiles(repository, baselines);
                WriteReviewStep([.. baselines.Keys], output);
                return 0;
            }

            var result = Attach(repository, harness, input, output, warning, checkOtherHarness: !guided);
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

        if (enrolled.Length == 0)
        {
            return 0;
        }

        var applied = AecApplication.ApplyEnrolledProviders(repository, codexHome, copilotHome, output, warning,
            enrolled.Select(harness => harness.Provider).ToArray(), head);
        if (applied == 0)
        {
            ApplySetupSkills(repository, enrolled, head, input, output);
        }

        return applied;
    }

    private static void ReportHarnesses(Harness[] harnesses, TextWriter output)
    {
        foreach (var harness in harnesses)
        {
            output.WriteLine(Directory.Exists(harness.Home)
                ? $"{harness.Provider}: found {harness.Home}"
                : $"{harness.Provider}: skipped (home not found at {harness.Home})");
        }
    }

    private static bool? AskToEnroll(Harness harness, string platform, TextReader input, TextWriter output)
    {
        output.WriteLine($"{harness.Provider}: enroll this harness for {platform}? [yes/no]");
        output.Flush();
        var answer = input.ReadLine();
        if (answer is null)
        {
            output.WriteLine($"{harness.Provider}: setup stopped at end of input. Rerun aec init to continue.");
            return null;
        }

        var accepted = string.Equals(answer.Trim(), "yes", StringComparison.OrdinalIgnoreCase);
        if (!accepted)
        {
            output.WriteLine($"{harness.Provider}: enrollment skipped");
        }

        return accepted;
    }

    private static Harness[]? ReadDraftProviders(string repository, Harness[] harnesses)
    {
        var result = GitProcess.Run(repository, "config", "--local", "--null", "--get-all", DraftProvidersKey);
        if (result.ExitCode == 1)
        {
            return null;
        }

        var value = GitProcess.RequireSuccess(result, "Git could not read guided setup selections").Output;
        var entries = value.TrimEnd('\0').Split(',');
        var selected = new List<Harness>();
        foreach (var harness in harnesses)
        {
            var entry = entries.FirstOrDefault(entry => entry == harness.Provider ||
                entry.StartsWith(harness.Provider + "=", StringComparison.Ordinal));
            if (entry is null)
            {
                continue;
            }

            var fingerprint = entry == harness.Provider ? string.Empty : entry[(harness.Provider.Length + 1)..];
            if (entry != harness.Provider && fingerprint != "missing" &&
                !InstructionTargetDigest.IsValid(fingerprint))
            {
                throw new InvalidDataException("Guided setup instruction fingerprint is invalid.");
            }

            selected.Add(harness with { Fingerprint = fingerprint });
        }

        if (selected.Count == 0 || value != string.Join(",", selected.Select(harness => harness.DraftEntry)) + '\0')
        {
            throw new InvalidDataException("Guided setup selections are invalid.");
        }

        var gitDirectory = Path.Combine(repository, ".git");
        AecApplication.EnsureRealDirectory(gitDirectory, "Guided setup Git directory");
        InitCommand.EnsureContainedGitMetadata(repository, gitDirectory);
        return [.. selected];
    }

    private static Dictionary<string, byte[]> PrepareDraft(
        string repository, Harness[] selected, string platform, string policy, bool isEmpty)
    {
        var files = new Dictionary<string, (byte[]? Current, byte[] Desired)>(StringComparer.Ordinal);
        var shared = ReadDraftFile(repository, SharedSource);
        var platformPolicy = ReadDraftFile(repository, policy);
        files.Add(SharedSource, (shared, shared ?? []));
        files.Add(policy, (platformPolicy, platformPolicy ?? []));
        for (var index = 0; index < selected.Length; index++)
        {
            var harness = selected[index];
            var baselines = PrepareBaseline(repository, harness, out var fingerprint, forNewRepository: true);
            foreach (var (path, file) in baselines)
            {
                files.Add(path, file);
            }

            if (isEmpty)
            {
                selected[index] = harness with { Fingerprint = fingerprint };
            }

            var overlay = ReadDraftFile(repository, harness.Overlay);
            files.Add(harness.Overlay, (overlay, overlay ?? []));
            var target = harness.Target(platform);
            var rendered = StrictUtf8.GetBytes(InstructionSections.Render(Decode(shared), Decode(platformPolicy), Decode(overlay)));
            files.Add(target, (ReadDraftFile(repository, target), rendered));
        }

        foreach (var (path, file) in files)
        {
            if (file.Desired is { Length: > AecApplication.MaximumTextBytes })
            {
                throw new InvalidDataException($"Guided setup file exceeds 1 MiB: {path}");
            }
        }

        if (isEmpty)
        {
            if (Directory.EnumerateFileSystemEntries(repository).Any())
            {
                throw new IOException("The data directory changed during setup. Rerun aec init.");
            }

            GitRepository.InitializeEmptyRepository(repository, "main", "Git could not initialize the AEC data repository");
            GitRepository.SetLocalConfiguration(repository, DraftProvidersKey,
                string.Join(",", selected.Select(harness => harness.DraftEntry)), "Git could not save setup selections");
            GitRepository.SetLocalConfiguration(repository, "core.autocrlf", "false",
                "Git could not configure exact instruction bytes");
        }
        else if (GitRepository.InspectOptionalHeadCommit(repository, ignoreReplacementObjects: true).ExitCode != 1)
        {
            throw new InvalidOperationException("Repository HEAD changed during setup. Rerun aec init.");
        }

        WriteDraftFiles(repository, files);
        return files.ToDictionary(file => file.Key, file => file.Value.Desired, StringComparer.Ordinal);
    }

    private static Dictionary<string, (byte[]? Current, byte[] Desired)> PrepareBaseline(
        string repository, Harness harness) => PrepareBaseline(repository, harness, out _);

    private static Dictionary<string, (byte[]? Current, byte[] Desired)> PrepareBaseline(
        string repository, Harness harness, out string? fingerprint, bool forNewRepository = false)
    {
        RuntimePathGuard.EnsureRuntimeOutsideRepository(repository, harness.Home, harness.FileName,
            "Provider runtime target");
        var files = new Dictionary<string, (byte[]? Current, byte[] Desired)>(StringComparer.Ordinal);
        var currentBaseline = ReadDraftFile(repository, harness.Baseline);
        var baseline = currentBaseline;
        fingerprint = null;
        if (baseline is null)
        {
            AecApplication.EnsureRealDirectory(harness.Home, "Provider home");
            var runtime = AecApplication.ReadOptionalTextFile(Path.Combine(harness.Home, harness.FileName),
                "Provider runtime instructions");
            fingerprint = InstructionFingerprint(runtime);
            baseline = (harness.Provider, forNewRepository) switch
            {
                (AecIdentifiers.Codex, true) => AecInstructionBlock.MergeForGuidedBaseline(runtime ?? [], repository),
                (_, true) => CopilotInstructionBlock.MergeForGuidedBaseline(runtime ?? [], repository),
                (AecIdentifiers.Codex, false) => AecInstructionBlock.Merge(runtime ?? [], repository),
                _ => CopilotInstructionBlock.Merge(runtime ?? [], repository)
            };
            if (baseline.Length > AecApplication.MaximumTextBytes)
            {
                throw new InvalidDataException($"Guided setup file exceeds 1 MiB: {harness.Baseline}");
            }
        }

        files.Add(harness.Baseline, (currentBaseline, baseline));
        if (harness.Provider == AecIdentifiers.Codex)
        {
            const string config = AecApplication.ConfigSourceRelativePath;
            var currentConfig = ReadDraftFile(repository, config);
            var configDraft = currentConfig;
            if (configDraft is null)
            {
                var runtimePath = Path.Combine(harness.Home, "config.toml");
                var runtime = AecApplication.ReadOptionalTextFile(runtimePath, "Runtime config");
                var personality = runtime is null ? null : CodexPersonalityConfig.ReadRuntime(runtime, runtimePath);
                configDraft = CodexPersonalityConfig.PlanCanonicalUpdate(null, config,
                    personality ?? CodexPersonality.None).Content;
            }

            files.Add(config, (currentConfig, configDraft));
        }

        return files;
    }

    private static void WriteDraftFiles(
        string repository, Dictionary<string, (byte[]? Current, byte[] Desired)> files)
    {
        foreach (var (relativePath, (current, desired)) in files)
        {
            if (current is not null && current.AsSpan().SequenceEqual(desired))
            {
                continue;
            }

            var path = Path.Combine(repository, relativePath);
            var directory = Path.GetDirectoryName(path)!;
            AecApplication.EnsureNoLinksInExistingPath(directory, "Guided setup file directory");
            Directory.CreateDirectory(directory);
            AtomicFile.ReplaceIfUnchanged(path, current, desired, "Guided setup file",
                UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    private static void WriteDraftReview(IEnumerable<string> paths, TextWriter output)
    {
        output.WriteLine("Setup paused for review. Add any shared instructions and provider overlays you want to apply.");
        output.WriteLine("Existing provider instructions are preserved in the baselines. Copy any you want applied into the authored files.");
        output.WriteLine("Review these files in the data directory:");
        foreach (var path in paths)
        {
            output.WriteLine($"  {path}");
        }
    }

    private static int ReviewAndFinish(
        string repository, Harness[] selected, string platform, string policy,
        TextReader input, TextWriter output, TextWriter warning)
    {
        if (!HasCapturedDraftSkills(repository))
        {
            CaptureDraftSkills(repository, selected, input, output);
        }

        var reviewed = PrepareDraft(repository, selected, platform, policy, isEmpty: false);
        var skills = PersonalSkillsCommand.ReadSetupDraft(repository);
        WriteDraftReview(reviewed.Keys.Concat(skills.Keys), output);
        var approvedPreviousRepositories = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var harness in selected)
        {
            var runtime = ReadCapturedRuntime(repository, harness, reviewed[harness.Baseline]);
            var previous = harness.Provider == AecIdentifiers.Codex
                ? AecInstructionBlock.ReadRepositoryBinding(runtime ?? [], allowLegacyProviderUpgrade: true)?.Repository
                : CopilotInstructionBlock.ReadRepositoryBinding(runtime ?? []);
            if (previous is null || AecInstructionBlock.RepositoryPathsEqual(previous, repository))
            {
                continue;
            }

            output.WriteLine($"{harness.Provider}: confirm the local repository change before committing setup.");
            if (!LocalRepositoryBinding.ConfirmChange(previous, repository, input, output))
            {
                output.WriteLine("Repository change declined. Setup drafts saved. Rerun aec init to continue.");
                return 1;
            }

            approvedPreviousRepositories.Add(harness.Provider, previous);
        }

        output.WriteLine("Commit these reviewed files and apply setup to the selected harnesses? [yes/no]");
        output.Flush();
        if (!string.Equals(input.ReadLine()?.Trim(), "yes", StringComparison.OrdinalIgnoreCase))
        {
            output.WriteLine("Setup drafts saved. Rerun aec init when ready to continue.");
            return 0;
        }

        var commit = CommitDraft(repository, selected, reviewed, skills);
        output.WriteLine($"Created setup commit {commit}.");
        return FinishSetup(repository, selected, platform, commit, input, output, warning,
            approvedPreviousRepositories);
    }

    private static byte[]? ReadCapturedRuntime(string repository, Harness harness, byte[] baseline)
    {
        AecApplication.EnsureNoLinksInExistingPath(harness.Home, "Provider home path");
        AecApplication.EnsureRealDirectory(harness.Home, "Provider home");
        var runtimePath = Path.Combine(harness.Home, harness.FileName);
        var runtime = AecApplication.ReadOptionalTextFile(runtimePath, "Provider runtime instructions");
        EnsureCapturedInstructions(repository, harness.Provider, runtimePath, runtime, harness.Fingerprint!, baseline);
        return runtime;
    }

    private static string CommitDraft(
        string repository, Harness[] selected, Dictionary<string, byte[]> reviewed,
        Dictionary<string, PersonalSkillsCommand.SkillFile> skills)
    {
        const string branch = "refs/heads/main";
        if (GitRepository.ReadSymbolicHeadWithoutReplacements(repository, "Could not inspect the setup branch").Trim() != branch ||
            GitRepository.InspectOptionalHeadCommit(repository, ignoreReplacementObjects: true).ExitCode != 1)
        {
            throw new InvalidOperationException("The setup branch changed during review. Rerun aec init.");
        }

        foreach (var (path, expected) in reviewed)
        {
            if (ReadDraftFile(repository, path) is not { } current || !current.AsSpan().SequenceEqual(expected))
            {
                throw new InvalidOperationException($"The reviewed file changed: {path}. Rerun aec init to review it again.");
            }
        }

        foreach (var harness in selected)
        {
            _ = ReadCapturedRuntime(repository, harness, reviewed[harness.Baseline]);
        }

        GuidedInitializationHistory.ValidateDraft(repository, reviewed);
        var currentSkills = PersonalSkillsCommand.ReadSetupDraft(repository);
        if (currentSkills.Count != skills.Count || skills.Any(entry =>
            !currentSkills.TryGetValue(entry.Key, out var current) || current.Executable != entry.Value.Executable ||
            !current.Bytes.AsSpan().SequenceEqual(entry.Value.Bytes)))
        {
            throw new InvalidOperationException("Personal skill drafts changed during review. Rerun aec init to review them again.");
        }

        var files = reviewed.Concat(skills.Select(entry => KeyValuePair.Create(entry.Key, entry.Value.Bytes))).ToArray();
        var outsideReview = GitRepository.ReadWorktreeStatus(repository, "Git could not inspect setup changes",
            ignoreReplacementObjects: true,
            [".", $":(top,exclude,literal){PersonalSkillsCommand.CanonicalDirectory}",
                .. reviewed.Keys.Select(path => $":(top,exclude,literal){path}")]);
        if (outsideReview.Output.Length != 0)
        {
            throw new InvalidOperationException("The repository contains changes outside the reviewed setup files.");
        }

        GitRepository.RequireAuthorIdentity(repository);
        GitRepository.RequireCommitterIdentity(repository);
        GitRepository.StagePaths(repository, "Git could not stage reviewed setup files", [.. reviewed.Keys]);
        // Bound the Git command lines for skill collections with many files.
        foreach (var paths in skills.Keys.Select(path => $":(top,literal){path}").Chunk(32))
        {
            GitProcess.RunRequired(repository, "Git could not stage reviewed personal skills",
                ["-c", $"core.filemode={(OperatingSystem.IsWindows() ? "false" : "true")}",
                    "add", "--force", "--", .. paths]);
        }
        var staged = files.Select(file =>
        {
            var blob = GitRepository.ReadStagedObjectIdWithoutReplacements(repository, file.Key,
                "Git could not inspect a staged setup file");
            var content = GitRepository.ReadBlob(repository, blob, "Git could not read a staged setup file");
            if (!content.AsSpan().SequenceEqual(file.Value))
            {
                throw new InvalidOperationException($"Git staged different bytes for {file.Key}. Rerun aec init to review the file.");
            }

            return (file.Key, blob);
        }).ToArray();
        var modes = files.ToDictionary(file => file.Key, file =>
            skills.TryGetValue(file.Key, out var skill) && skill.Executable ? "100755" : "100644",
            StringComparer.Ordinal);
        BackupCommand.CommitStagedIndex(repository, GuidedInitializationHistory.InitialCommitSubject, staged,
            branch, expectedParent: null, modes);
        return GitRepository.ResolveHeadCommit(repository);
    }

    private static int FinishSetup(
        string repository, Harness[] selected, string platform, string commit,
        TextReader input, TextWriter output, TextWriter warning,
        IReadOnlyDictionary<string, string>? approvedPreviousRepositories = null)
    {
        EnsureHead(commit, InitCommand.ValidateCompletedRepositoryForEnrollment(repository));
        foreach (var harness in selected)
        {
            _ = CommittedTargetValidator.Read(repository, platform, harness.Provider);
        }

        output.WriteLine("Setup commit is ready. If attachment stops, rerun aec init to finish.");
        foreach (var harness in selected)
        {
            EnsureHead(commit, GitRepository.ResolveHeadCommit(repository));
            output.WriteLine($"{harness.Provider}: applying the reviewed setup");
            var result = Attach(repository, harness, input, output, warning, checkOtherHarness: false,
                approvedPreviousRepository: approvedPreviousRepositories?.GetValueOrDefault(harness.Provider));
            if (result != 0)
            {
                return result;
            }
        }

        ApplySetupSkills(repository, selected, commit, input, output);
        if (HasCapturedDraftSkills(repository))
        {
            GitProcess.RunRequired(repository, "Git could not clear the personal skill capture marker",
                "config", "--local", "--unset", DraftSkillsCapturedKey);
        }

        GitProcess.RunRequired(repository, "Git could not clear the completed setup marker",
            "config", "--local", "--unset", DraftProvidersKey);
        output.WriteLine("Setup complete. You can configure a Git remote and publish this repository to sync it across machines.");
        return 0;
    }

    private static void CaptureDraftSkills(string repository, Harness[] selected, TextReader input,
        TextWriter output, Action? prepareRepository = null)
    {
        PersonalSkillsCommand.CaptureSetupDraft(repository, HarnessHome(selected, AecIdentifiers.Codex),
            HarnessHome(selected, AecIdentifiers.Copilot), input, output, prepareRepository);
        GitRepository.SetLocalConfiguration(repository, DraftSkillsCapturedKey, "true",
            "Git could not record completed personal skill capture");
    }

    private static bool HasCapturedDraftSkills(string repository)
    {
        var captured = GitProcess.Run(repository, "config", "--local", "--get", DraftSkillsCapturedKey);
        return captured.ExitCode != 1 &&
            GitProcess.RequireSuccess(captured, "Git could not inspect personal skill capture state").Output.Trim() == "true";
    }

    private static void ApplySetupSkills(string repository, Harness[] selected, string commit,
        TextReader input, TextWriter output) =>
        PersonalSkillsCommand.ApplySetupSkills(repository, commit, HarnessHome(selected, AecIdentifiers.Codex),
            HarnessHome(selected, AecIdentifiers.Copilot), input, output);

    private static string? HarnessHome(Harness[] selected, string provider) =>
        selected.FirstOrDefault(harness => harness.Provider == provider)?.Home;

    private static byte[]? ReadDraftFile(string repository, string relativePath)
    {
        var path = Path.Combine(repository, relativePath);
        AecApplication.EnsureNoLinksInExistingPath(Path.GetDirectoryName(path)!, "Guided setup file directory");
        return AecApplication.ReadOptionalTextFile(path, "Guided setup file");
    }

    private static string Decode(byte[]? content) => content is null ? string.Empty : StrictUtf8.GetString(content);

    private static int Attach(
        string repository, Harness harness, TextReader input, TextWriter output, TextWriter warning,
        bool checkOtherHarness = true, string? approvedPreviousRepository = null)
    {
        if (checkOtherHarness)
        {
            var other = harness.Provider == AecIdentifiers.Codex ? AecIdentifiers.Copilot : AecIdentifiers.Codex;
            AecApplication.EnsureOtherImplicitHarnessUsesRepository(repository, other);
        }
        return harness.Provider == AecIdentifiers.Codex
            ? InitCommand.Run(repository, harness.Home, input, output, warning,
                harness.Fingerprint, approvedPreviousRepository)
            : CopilotInitCommand.Run(repository, harness.Home, input, output,
                harness.Fingerprint, approvedPreviousRepository);
    }

    internal static void EnsureCapturedInstructions(string repository, string provider, string runtimePath,
        byte[]? runtime, string fingerprint, byte[] baseline)
    {
        // Older drafts recorded only the provider names. Their normalized baseline is the only capture available.
        var matches = fingerprint.Length != 0
            ? fingerprint == InstructionFingerprint(runtime)
            : MatchesLegacyCapture(repository, provider, runtime ?? [], baseline);
        if (!matches)
        {
            throw new InvalidOperationException($"Live instructions at {runtimePath} changed since guided setup captured them. " +
                "Save your edits separately, restore the original live instructions, and rerun aec init.");
        }
    }

    private static string InstructionFingerprint(byte[]? runtime) =>
        runtime is null ? "missing" : InstructionTargetDigest.Compute(runtime);

    private static bool MatchesLegacyCapture(string repository, string provider, byte[] runtime, byte[] baseline)
    {
        if (runtime.AsSpan().SequenceEqual(baseline))
        {
            return true;
        }

        // Normalizing an existing managed block could mask edits to its contents.
        return provider == AecIdentifiers.Codex
            ? AecInstructionBlock.ReadRepositoryBinding(runtime) is null &&
                baseline.AsSpan().SequenceEqual(AecInstructionBlock.Merge(runtime, repository))
            : CopilotInstructionBlock.ReadManagedBinding(runtime) is null &&
                baseline.AsSpan().SequenceEqual(CopilotInstructionBlock.Merge(runtime, repository));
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

    private sealed record Harness(string Provider, string Home, string Baseline, string FileName,
        string? Fingerprint = null)
    {
        public string DraftEntry => string.IsNullOrEmpty(Fingerprint) ? Provider : $"{Provider}={Fingerprint}";
        public string[] BaselinePaths => Provider == AecIdentifiers.Codex
            ? [Baseline, AecApplication.ConfigSourceRelativePath]
            : [Baseline];
        public string Overlay => $"environment/providers/{Provider}/overlay.md";
        public string Target(string platform) => $"environment/targets/{platform}/{Provider}/{FileName}";
    }
}
