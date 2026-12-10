namespace Aec;

internal static class InitCommand
{
    private const string LegacyInitializedRootSubject = "Initialize AEC data repository";

    public static int Run(
        string directoryPath,
        string codexHome,
        TextReader input,
        TextWriter output,
        TextWriter warning,
        string? guidedInstructionsFingerprint = null,
        string? approvedPreviousRepository = null)
    {
        var targetWasMissing = !Directory.Exists(directoryPath);
        var isFreshTarget = IsFreshTarget(directoryPath);
        AecApplication.EnsureNoLinksInExistingPath(codexHome, "Codex home path");
        AecApplication.EnsureRealDirectory(codexHome, "Codex home");
        RuntimePathGuard.EnsureRuntimeOutsideRepository(directoryPath, codexHome);

        var runtimePath = Path.Combine(codexHome, "AGENTS.md");
        EnsureGitIsAvailable();

        var history = isFreshTarget ? null : FindCompletedInitializationHistory(directoryPath);
        if (history is not null)
        {
            CompletedSnapshot completed;
            try
            {
                completed = LoadCompletedRepository(directoryPath, history: history);
            }
            catch (Exception exception)
            {
                throw NotAttachable(directoryPath, exception);
            }

            var platform = RenderCommand.CurrentPlatform();
            if (CommittedTargetValidator.IsEnrolled(
                    directoryPath, completed.Commit, platform, AecIdentifiers.Codex))
            {
                return AttachEnrolledRepository(
                    directoryPath,
                    codexHome,
                    runtimePath,
                    input,
                    completed,
                    platform,
                    output,
                    warning,
                    guidedInstructionsFingerprint,
                    approvedPreviousRepository);
            }

            return AttachCompletedRepository(
                directoryPath,
                codexHome,
                runtimePath,
                input,
                completed,
                output,
                warning);
        }

        // Fresh and partial-baseline flows validate all managed runtime input before
        // installing the skill or creating repository state.
        _ = AecApplication.ReadRequiredTextFile(runtimePath, "Runtime target");
        var runtimeConfigPath = Path.Combine(codexHome, "config.toml");
        var runtimeConfig = AecApplication.ReadOptionalTextFile(
            runtimeConfigPath,
            "Runtime config");
        var runtimePersonality = runtimeConfig is null
            ? null
            : CodexPersonalityConfig.ReadRuntime(runtimeConfig, runtimeConfigPath);
        if (runtimePersonality is null)
        {
            warning.WriteLine(
                "warning: runtime config does not declare root `personality`; " +
                "`personality = \"none\"` will be enrolled and added after " +
                "the initialization commits.");
        }
        // Validate the eventual runtime edit before skill or repository mutation.
        // Apply plans it again later to retain its compare-before-replace guard.
        _ = CodexPersonalityConfig.PlanRuntimeUpdate(
            runtimeConfig,
            runtimeConfigPath,
            runtimePersonality ?? CodexPersonality.None);

        BaselineSnapshot baseline;
        if (isFreshTarget)
        {
            EnsureFreshCommitIdentity(directoryPath, targetWasMissing);
            AecSkillInstaller.Install(codexHome);
            InitializeRepository(directoryPath);

            BackupCommand.RunForInitialization(
                directoryPath,
                codexHome,
                runtimePersonality,
                TextWriter.Null);
            baseline = LoadBaseline(
                directoryPath,
                runtimePath,
                runtimePersonality);
        }
        else
        {
            try
            {
                baseline = LoadBaseline(
                    directoryPath,
                    runtimePath,
                    runtimePersonality);
            }
            catch (Exception exception)
            {
                throw NotResumable(directoryPath, exception);
            }

            EnsureCommitIdentity(directoryPath);
        }

        var merged = AecInstructionBlock.Merge(baseline.Content, directoryPath);
        if (!baseline.WorkingSource.AsSpan().SequenceEqual(baseline.Content) &&
            !baseline.WorkingSource.AsSpan().SequenceEqual(merged))
        {
            var exception = new InvalidOperationException(
                "Canonical source is neither the committed baseline nor the expected managed instructions.");
            throw isFreshTarget ? exception : NotResumable(directoryPath, exception);
        }

        if (!isFreshTarget)
        {
            AecSkillInstaller.Install(codexHome);
            GitRepository.SetLocalConfiguration(directoryPath, "core.autocrlf", "false",
                "Git could not configure exact instruction bytes");
        }

        var sourcePath = Path.Combine(directoryPath, AecApplication.SourceRelativePath);
        if (!baseline.WorkingSource.AsSpan().SequenceEqual(merged))
        {
            AtomicFile.ReplaceIfUnchanged(
                sourcePath,
                baseline.WorkingSource,
                merged,
                "Canonical source");
        }

        var configSourcePath = Path.Combine(
            directoryPath,
            AecApplication.ConfigSourceRelativePath);
        if (!MatchesOptionalBytes(baseline.WorkingConfig, baseline.Config))
        {
            AtomicFile.ReplaceIfUnchanged(
                configSourcePath,
                baseline.WorkingConfig,
                baseline.Config,
                "Canonical config");
        }

        var initializationCommit = BackupCommand.CommitCanonicalEnvironment(
            directoryPath,
            baseline.Commit,
            merged,
            baseline.Config);
        ApplyCommand.RunForInitialization(
            directoryPath,
            codexHome,
            TextWriter.Null,
            baseline.Content,
            baseline.RuntimePersonality,
            initializationCommit,
            merged,
            baseline.Config);

        VerifyInitializationResult(
            directoryPath,
            sourcePath,
            runtimePath,
            initializationCommit,
            merged,
            baseline.Config);

        output.WriteLine("initialized");
        return 0;
    }

    private static int AttachCompletedRepository(
        string repository,
        string codexHome,
        string runtimePath,
        TextReader input,
        CompletedSnapshot completed,
        TextWriter output,
        TextWriter warning)
    {
        var pathMatches = AecInstructionBlock.RepositoryPathsEqual(
            completed.Binding.Repository,
            repository);
        var runtime = AecApplication.ReadOptionalTextFile(runtimePath, "Runtime target");
        var runtimeBinding = runtime is null
            ? null
            : AecInstructionBlock.ReadRepositoryBinding(runtime);
        var existingRepository = runtimeBinding?.Repository ?? completed.Binding.Repository;
        var changesBinding = !AecInstructionBlock.RepositoryPathsEqual(existingRepository, repository);
        var alreadyBoundLocally = !pathMatches && runtimeBinding is not null &&
            !changesBinding;
        // Preflight both managed runtime inputs before installing the skill or
        // applying a local rebind; Apply repeats the reads before changing either file.
        var runtimeConfigPath = Path.Combine(codexHome, "config.toml");
        var runtimeConfig = AecApplication.ReadOptionalTextFile(
            runtimeConfigPath,
            "Runtime config");
        var runtimePersonality = runtimeConfig is null
            ? null
            : CodexPersonalityConfig.ReadRuntime(runtimeConfig, runtimeConfigPath);
        var desiredPersonality = CodexPersonalityConfig.ReadCanonical(
            completed.Config,
            Path.Combine(repository, AecApplication.ConfigSourceRelativePath));
        // A deterministic planning failure must happen before skill installation
        // and, for a moved repository, before the runtime-only rebind.
        _ = CodexPersonalityConfig.PlanRuntimeUpdate(
            runtimeConfig,
            runtimeConfigPath,
            desiredPersonality);

        if (changesBinding)
        {
            if (!LocalRepositoryBinding.ConfirmChange(existingRepository, repository, input, output))
            {
                return 1;
            }
            LocalRepositoryBinding.EnsureUnchanged(repository, completed.Commit, runtimePath, runtime);
        }

        if (alreadyBoundLocally)
        {
            // The path was already confirmed on this machine. Preserve its
            // possibly newer portable runtime block; status/apply own drift.
            AecSkillInstaller.Install(codexHome);
            if (!string.Equals(completed.Commit, GitRepository.ResolveHeadCommit(repository),
                    StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "Repository HEAD changed during Codex attachment verification.");
            }

            output.WriteLine("initialized");
            return 0;
        }

        if (pathMatches)
        {
            AecSkillInstaller.Install(codexHome);
            ApplyCommand.RunForAttachment(
                repository,
                codexHome,
                TextWriter.Null,
                warning,
                runtime,
                runtimePersonality,
                completed.Commit,
                completed.Content,
                completed.Config);
            VerifyInitializationResult(
                repository,
                Path.Combine(repository, AecApplication.SourceRelativePath),
                runtimePath,
                completed.Commit,
                completed.Content,
                completed.Config);
            if (changesBinding)
            {
                LocalRepositoryBinding.WriteChanged(repository, output);
            }
            else
            {
                output.WriteLine("initialized");
            }
            return 0;
        }

        var sourcePath = Path.Combine(repository, AecApplication.SourceRelativePath);
        // The committed source belongs to the shared data history; only this
        // machine's runtime control block should contain its checkout path.
        var rebound = AecInstructionBlock.RebindRepository(completed.Content, repository);
        AecSkillInstaller.Install(codexHome);
        ApplyCommand.RunForAttachment(
            repository,
            codexHome,
            TextWriter.Null,
            warning,
            runtime,
            runtimePersonality,
            completed.Commit,
            completed.Content,
            completed.Config,
            rebound);
        VerifyInitializationResult(
            repository,
            sourcePath,
            runtimePath,
            completed.Commit,
            completed.Content,
            completed.Config,
            rebound);

        LocalRepositoryBinding.WriteChanged(repository, output);
        return 0;
    }

    private static int AttachEnrolledRepository(
        string repository,
        string codexHome,
        string runtimePath,
        TextReader input,
        CompletedSnapshot completed,
        string platform,
        TextWriter output,
        TextWriter warning,
        string? guidedInstructionsFingerprint,
        string? approvedPreviousRepository)
    {
        var target = CommittedTargetValidator.Read(repository, platform, AecIdentifiers.Codex);
        var runtime = AecApplication.ReadOptionalTextFile(runtimePath, "Runtime target");
        var runtimeBinding = runtime is null
            ? null
            : AecInstructionBlock.ReadRepositoryBinding(runtime);
        var locallyBound = runtimeBinding is not null &&
            AecInstructionBlock.RepositoryPathsEqual(runtimeBinding.Repository, repository);
        if (locallyBound && runtimeBinding!.Platform is not null &&
            !string.Equals(runtimeBinding.Platform, platform, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Codex runtime instructions are bound to a different AEC platform.");
        }
        var alreadyAttached = locallyBound && runtimeBinding!.Platform is not null;
        if (!alreadyAttached && guidedInstructionsFingerprint is not null)
        {
            GuidedInitCommand.EnsureCapturedInstructions(repository, AecIdentifiers.Codex,
                runtimePath, runtime, guidedInstructionsFingerprint, completed.Content);
        }

        var existingRepository = runtimeBinding?.Repository ?? completed.Binding.Repository;
        var changesBinding = !AecInstructionBlock.RepositoryPathsEqual(existingRepository, repository);
        var configPath = Path.Combine(codexHome, "config.toml");
        var runtimeConfig = AecApplication.ReadOptionalTextFile(configPath, "Runtime config");
        var personality = CodexPersonalityConfig.ReadCanonical(
            completed.Config,
            Path.Combine(repository, AecApplication.ConfigSourceRelativePath));
        var configUpdate = CodexPersonalityConfig.PlanRuntimeUpdate(
            runtimeConfig, configPath, personality);

        if (changesBinding)
        {
            if (!LocalRepositoryBinding.ConfirmChange(
                    existingRepository, repository, input, output, approvedPreviousRepository))
            {
                return 1;
            }
            LocalRepositoryBinding.EnsureUnchanged(repository, completed.Commit, runtimePath, runtime);
        }

        // A locally bound portable runtime belongs to status/apply, not init.
        // A legacy block is upgraded once so this enrollment uses its target.
        if (alreadyAttached)
        {
            AecSkillInstaller.Install(codexHome);
            VerifyEnrolledInputs(repository, completed, platform, target);
            output.WriteLine("initialized");
            return 0;
        }

        var includeChatGptGuidance = AecInstructionBlock.IncludesChatGptGuidance(
            runtimeBinding?.Version) ||
            AecInstructionBlock.IncludesChatGptGuidance(completed.Binding.Version);
        var desired = AecInstructionBlock.MergeForPortableTarget(
            target, repository, platform, includeChatGptGuidance);
        AecSkillInstaller.Install(codexHome);
        VerifyEnrolledInputs(repository, completed, platform, target);

        if (configUpdate.Changed)
        {
            if (configUpdate.Inserted)
            {
                warning.WriteLine(
                    "warning: runtime config does not declare root `personality`; " +
                    "the committed value will be added.");
            }

            AtomicFile.ReplaceIfUnchanged(
                configPath, runtimeConfig, configUpdate.Content, "Runtime config",
                UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        try
        {
            // The repository is shared, but only this machine's runtime gets its
            // checkout path. Recheck after the config step before replacing instructions.
            VerifyEnrolledInputs(repository, completed, platform, target);
            if (runtime is null || !runtime.AsSpan().SequenceEqual(desired))
            {
                AtomicFile.ReplaceIfUnchanged(runtimePath, runtime, desired, "Runtime target");
            }

            VerifyEnrolledInputs(repository, completed, platform, target);
            if (!AecApplication.ReadRequiredTextFile(runtimePath, "Runtime target")
                    .AsSpan().SequenceEqual(desired) ||
                !AecApplication.ReadRequiredTextFile(configPath, "Runtime config")
                    .AsSpan().SequenceEqual(configUpdate.Content))
            {
                throw new IOException("Codex runtime verification failed after enrolled init.");
            }
        }
        catch (Exception exception) when (configUpdate.Changed &&
            exception is IOException or InvalidOperationException or InvalidDataException)
        {
            throw new InvalidOperationException(
                $"Enrolled Codex init stopped after the config step. Config at {configPath} " +
                $"may be updated; instructions at {runtimePath} may not be. " +
                "Inspect both runtime files before retrying; no automatic rollback was attempted.",
                exception);
        }

        if (changesBinding)
        {
            LocalRepositoryBinding.WriteChanged(repository, output);
        }
        else
        {
            output.WriteLine("initialized");
        }
        return 0;
    }

    private static void VerifyEnrolledInputs(
        string repository,
        CompletedSnapshot completed,
        string platform,
        byte[] expectedTarget)
    {
        if (!string.Equals(completed.Commit, GitRepository.ResolveHeadCommit(repository),
                StringComparison.Ordinal) ||
            !CommittedTargetValidator.Read(repository, platform, AecIdentifiers.Codex)
                .AsSpan().SequenceEqual(expectedTarget) ||
            !CodexCanonicalFiles.ReadCommittedConfig(repository, completed.Commit)
                .AsSpan().SequenceEqual(completed.Config))
        {
            throw new InvalidOperationException(
                "Committed Codex environment changed during enrolled init.");
        }
    }

    internal static string ValidateCompletedRepositoryForEnrollment(
        string repository,
        params string[] allowedEnrollmentPaths)
    {
        // Enrollment already checked this machine's runtime binding. The
        // committed canonical block may retain another machine's checkout path.
        var history = ReadInitializationHistory(repository, required: true);
        if (history.RootSubject == GuidedInitializationHistory.InitialCommitSubject)
        {
            ValidateCompletedWorktree(repository, allowedEnrollmentPaths);
            return ValidateCompletedHistory(repository, history);
        }

        return LoadCompletedRepository(repository, allowedEnrollmentPaths, history).Commit;
    }

    private static CompletedSnapshot LoadCompletedRepository(
        string repository,
        string[]? allowedEnrollmentPaths = null,
        InitializationHistory? history = null)
    {
        AecApplication.EnsureSourceDirectories(repository);
        ValidateCompletedWorktree(repository, allowedEnrollmentPaths);
        var commit = GitRepository.ResolveHeadCommit(repository);
        var files = CommittedFileReader.ReadCommittedFiles(repository, commit,
            (AecApplication.SourceRelativePath, "Canonical source"),
            (AecApplication.ConfigSourceRelativePath, "Canonical config"));
        var content = files[0];
        var config = files[1];
        _ = CodexPersonalityConfig.ReadCanonical(
            config,
            Path.Combine(repository, AecApplication.ConfigSourceRelativePath));
        var binding = AecInstructionBlock.ReadRepositoryBinding(content)
            ?? throw new InvalidDataException(
                "Canonical instructions do not contain a supported initialized AEC block.");

        history ??= ReadInitializationHistory(repository, required: true);
        if (!string.Equals(commit, ValidateCompletedHistory(repository, history), StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Repository HEAD changed while completed initialization was inspected.");
        }

        return new CompletedSnapshot(commit, content, config, binding);
    }

    private static void ValidateCompletedWorktree(string repository, string[]? allowedEnrollmentPaths)
    {
        AecApplication.EnsureRealDirectory(repository, "Repository");
        var gitDirectory = Path.Combine(repository, ".git");
        AecApplication.EnsureRealDirectory(gitDirectory, "Git directory");
        EnsureContainedGitMetadata(repository, gitDirectory);
        BackupCommand.ValidateRepository(repository);
        EnsureMainBranch(repository);
        if (allowedEnrollmentPaths is null)
        {
            BackupCommand.EnsureNoChangesOutsideManagedSources(repository);
        }
        else
        {
            // Enrollment can leave a target and an empty policy uncommitted for review.
            var status = GitRepository.ReadWorktreeStatus(
                repository,
                "Git could not inspect enrollment changes", ignoreReplacementObjects: false,
                [".", .. allowedEnrollmentPaths.Select(path => $":(top,exclude,literal){path}")]);
            if (status.Output.Length != 0)
            {
                throw new InvalidOperationException(
                    "Repository has changes outside the selected enrollment target.");
            }
        }
    }

    private static string ValidateCompletedHistory(string repository, InitializationHistory history)
    {
        var commit = GitRepository.ResolveHeadCommit(repository);
        if (history.Commits.Length != 0 &&
            !string.Equals(history.Commits[^1], commit, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Repository HEAD changed while completed initialization was inspected.");
        }

        if (history.RootSubject == GuidedInitializationHistory.InitialCommitSubject)
        {
            GuidedInitializationHistory.ValidateRoot(repository, history.Commits[0]);
        }
        else
        {
            ValidateInitializationHistory(repository, history);
        }

        // Pin the inspected snapshot after all history checks so a concurrent checkout
        // cannot silently redirect the later attachment apply.
        var currentCommit = GitRepository.ResolveHeadCommit(repository);
        if (!string.Equals(commit, currentCommit, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Repository HEAD changed while completed initialization was inspected.");
        }

        EnsureMainBranch(repository);
        return commit;
    }

    internal static void ValidateInitializationHistory(string repository)
    {
        // Migration needs the original history proof without init's main-branch
        // or clean-worktree requirements: interrupted section edits are separate.
        ValidateInitializationHistory(repository, ReadInitializationHistory(repository, required: true));
    }

    private static void ValidateInitializationHistory(string repository, InitializationHistory history)
    {
        if (history.RootSubject == LegacyInitializedRootSubject)
        {
            ValidateLegacyInitializedRoot(repository, history.Commits[0]);
            return;
        }
        if (history.Commits.Length < 2 || !IsBackupRootSubject(history.RootSubject))
        {
            throw new InvalidOperationException(
                "Repository does not contain the expected AEC initialization history.");
        }

        ValidateInitializationHistory(
            repository, history.Commits[0], history.Commits[1], history.RootSubject);
    }

    private static InitializationHistory? FindCompletedInitializationHistory(string repository)
    {
        var history = ReadInitializationHistory(repository, required: false);
        return history.RootSubject is LegacyInitializedRootSubject or GuidedInitializationHistory.InitialCommitSubject ||
            (history.Commits.Length >= 2 && IsBackupRootSubject(history.RootSubject))
            ? history
            : null;
    }

    private static InitializationHistory ReadInitializationHistory(string repository, bool required)
    {
        var commits = ReadFirstParentHistory(repository, required);
        var subject = commits.Length == 0 ? null : ReadCommitSubject(repository, commits[0]);
        return new InitializationHistory(commits, subject);
    }

    private static bool IsBackupRootSubject(string? subject) =>
        subject is BackupCommand.CommitMessage or BackupCommand.OrdinaryCommitMessage;

    private static void ValidateLegacyInitializedRoot(string repository, string commit)
    {
        var root = GitRepository.ReadCommitObject(repository, commit,
            "Git could not inspect the legacy AEC root");
        EnsureRootCommit(root);

        var entries = ReadTreeEntries(repository, commit);
        if (entries.Count != 1 + ChatGptInitCommand.ScaffoldFileNames.Length ||
            !entries.TryGetValue(AecApplication.SourceRelativePath, out var source) ||
            !ChatGptInitCommand.ScaffoldFileNames.All(name =>
                entries.ContainsKey($"environment/providers/chatgpt/{name}")))
        {
            throw new InvalidOperationException("The legacy AEC root has an unexpected tree shape.");
        }

        var content = ReadBoundedBlob(repository, source.ObjectId, "Legacy root canonical instructions");
        var binding = AecInstructionBlock.ReadRepositoryBinding(content);
        if (binding is null || binding.Platform is not null ||
            !AecInstructionBlock.IncludesChatGptGuidance(binding.Version))
        {
            throw new InvalidDataException("The legacy AEC root has no supported initialized Codex and ChatGPT block.");
        }
    }

    private static string[] ReadFirstParentHistory(string repository, bool required)
    {
        // First-parent order keeps the original lifecycle commits stable even when
        // later provider work introduces merge commits.
        var result = GitRepository.InspectFirstParentHistoryInChronologicalOrder(repository);
        if (result.ExitCode != 0)
        {
            if (required)
            {
                throw new InvalidOperationException(
                    $"Git could not inspect AEC initialization history (exit code {result.ExitCode}).");
            }

            return [];
        }

        return result.Output.Split(
            ['\r', '\n'],
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private static string ReadCommitSubject(string repository, string commit)
    {
        return GitRepository.ReadCommitSubject(repository, commit,
            "Git could not inspect AEC initialization history");
    }

    private static void ValidateInitializationHistory(
        string repository,
        string baselineCommit,
        string initializationCommit,
        string? baselineSubject)
    {
        var baselineObject = GitRepository.ReadCommitObject(repository, baselineCommit,
            "Git could not inspect the AEC baseline commit");
        EnsureRootCommit(baselineObject);
        var baselineFormat = baselineSubject switch
        {
            BackupCommand.CommitMessage => BaselineFormat.LegacyAgentsOnly,
            BackupCommand.OrdinaryCommitMessage => BaselineFormat.ManagedEnvironment,
            _ => throw new InvalidOperationException(
                "AEC initialization baseline has an unsupported commit subject.")
        };
        var baselineEntries = ReadTreeEntries(repository, baselineCommit);
        EnsureBaselineTreeShape(baselineEntries, baselineFormat);
        var baselineContent = ReadBoundedBlob(
            repository,
            baselineEntries[AecApplication.SourceRelativePath].ObjectId,
            "AEC initialization baseline canonical source");

        var initializationObject = GitRepository.ReadCommitObject(repository, initializationCommit,
            "Git could not inspect the AEC initialization commit");
        EnsureSingleParent(initializationObject, baselineCommit);

        var initializationEntries = ReadTreeEntries(repository, initializationCommit);
        var hasSource = initializationEntries.TryGetValue(
            AecApplication.SourceRelativePath,
            out var initializationEntry);
        var hasConfig = initializationEntries.TryGetValue(
            AecApplication.ConfigSourceRelativePath,
            out var initializationConfigEntry);
        var expectedEntryCount = hasConfig ? 2 : 1;
        if (!hasSource || initializationEntries.Count != expectedEntryCount ||
            (baselineFormat == BaselineFormat.ManagedEnvironment && !hasConfig))
        {
            throw new InvalidOperationException(
                "AEC initialization commit contains an unexpected tree shape.");
        }

        var initializedContent = ReadBoundedBlob(
            repository,
            initializationEntry!.ObjectId,
            "AEC initialization canonical source");
        var binding = AecInstructionBlock.ReadRepositoryBinding(initializedContent);
        if (binding is null)
        {
            throw new InvalidDataException(
                "AEC initialization commit does not contain a supported initialized block.");
        }

        var expectedInitializedContent = AecInstructionBlock.MergeForVersion(
            baselineContent,
            binding.Repository,
            binding.Version);
        if (!initializedContent.AsSpan().SequenceEqual(expectedInitializedContent))
        {
            throw new InvalidOperationException(
                "AEC initialization commit changed an unmanaged instruction.");
        }

        if (hasConfig)
        {
            var initializedConfig = ReadBoundedBlob(
                repository,
                initializationConfigEntry!.ObjectId,
                "AEC initialization canonical config");
            _ = CodexPersonalityConfig.ReadCanonical(
                initializedConfig,
                Path.Combine(repository, AecApplication.ConfigSourceRelativePath));

            if (baselineFormat == BaselineFormat.ManagedEnvironment &&
                !string.Equals(
                    baselineEntries[AecApplication.ConfigSourceRelativePath].ObjectId,
                    initializationConfigEntry.ObjectId,
                    StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "AEC initialization commit changed the baseline canonical config.");
            }
        }
    }

    internal static byte[] ReadBoundedBlob(
        string repository,
        string objectId,
        string label)
    {
        var sizeText = GitRepository.ReadObjectSizeText(repository, objectId,
            $"Git could not inspect {label} size");
        if (!long.TryParse(sizeText, out var size) ||
            size < 0 ||
            size > AecApplication.MaximumTextBytes)
        {
            throw new InvalidDataException($"{label} exceeds 1 MiB.");
        }

        var content = GitRepository.ReadBlob(repository, objectId,
            $"Git could not read {label}");
        if (content.LongLength != size)
        {
            throw new InvalidDataException($"{label} size changed while it was read.");
        }

        return content;
    }

    private static void VerifyContent(string path, byte[] expected, string label)
    {
        var actual = AecApplication.ReadRequiredTextFile(path, label);
        if (!actual.AsSpan().SequenceEqual(expected))
        {
            throw new IOException($"{label} verification failed after initialization.");
        }
    }

    private static bool IsFreshTarget(string path)
    {
        AecApplication.EnsureNoLinksInExistingPath(path, "Target directory path");
        var directory = new DirectoryInfo(path);
        directory.Refresh();

        if (directory.LinkTarget is not null)
        {
            throw new InvalidOperationException($"Target directory must not be a symbolic link: {path}");
        }

        if (directory.Exists)
        {
            if ((directory.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidOperationException($"Target directory must be a real directory: {path}");
            }

            if (directory.EnumerateFileSystemInfos().Any())
            {
                return false;
            }

            return true;
        }

        var file = new FileInfo(path);
        file.Refresh();
        if (file.LinkTarget is not null)
        {
            throw new InvalidOperationException($"Target directory must not be a symbolic link: {path}");
        }

        if (file.Exists)
        {
            throw new InvalidOperationException($"Target path is not a directory: {path}");
        }

        return true;
    }

    private static void EnsureGitIsAvailable()
    {
        try
        {
            GitRepository.RequireGitAvailable();
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            throw new InvalidOperationException("Git could not be started.", exception);
        }
    }

    private static void EnsureCommitIdentity(string? workingDirectory)
    {
        GitRepository.RequireAuthorIdentity(workingDirectory);
        GitRepository.RequireCommitterIdentity(workingDirectory);
    }

    private static void EnsureFreshCommitIdentity(
        string repository,
        bool removeRepositoryAfterProbe)
    {
        try
        {
            Directory.CreateDirectory(repository);
            GitRepository.InitializeEmptyRepository(repository, "main",
                "Git identity preflight repository could not be initialized");
            EnsureGitDirectory(repository);
            EnsureCommitIdentity(repository);
        }
        finally
        {
            // Restore the originally missing or empty target before any durable initialization.
            var gitDirectory = Path.Combine(repository, ".git");
            if (Directory.Exists(gitDirectory))
            {
                Directory.Delete(gitDirectory, recursive: true);
            }

            if (removeRepositoryAfterProbe && Directory.Exists(repository))
            {
                Directory.Delete(repository);
            }
        }
    }

    private static void InitializeRepository(string repository)
    {
        Directory.CreateDirectory(repository);
        GitRepository.InitializeEmptyRepository(repository, "main",
            "Git init failed");
        EnsureGitDirectory(repository);

        // Disable checkout conversion because both initialization commits must retain exact bytes.
        GitRepository.SetLocalConfiguration(repository, "core.autocrlf", "false",
            "Git could not configure exact instruction bytes");

        var sourcePath = Path.Combine(repository, AecApplication.SourceRelativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(sourcePath)!);
        AtomicFile.WriteNew(sourcePath, []);
    }

    private static void VerifyInitializationResult(
        string repository,
        string sourcePath,
        string runtimePath,
        string expectedCommit,
        byte[] expectedContent,
        byte[] expectedConfig,
        byte[]? expectedRuntimeContent = null)
    {
        var head = ResolveBaselineHead(repository, "Git could not verify initialized HEAD");
        if (!string.Equals(head, expectedCommit, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Repository HEAD changed after the initialization commit.");
        }

        EnsureMainBranch(repository);
        BackupCommand.EnsureNoChangesOutsideManagedSources(repository);
        var managedStatus = GitRepository.ReadWorktreeStatus(
                repository,
                "Git could not verify the initialized canonical environment", ignoreReplacementObjects: false,
            AecApplication.SourceRelativePath,
            AecApplication.ConfigSourceRelativePath);
        if (managedStatus.Output.Length != 0)
        {
            throw new InvalidOperationException(
                "Canonical environment is not clean after initialization.");
        }

        VerifyContent(sourcePath, expectedContent, "Canonical source");
        VerifyContent(runtimePath, expectedRuntimeContent ?? expectedContent, "Runtime target");
        var configSourcePath = Path.Combine(
            repository,
            AecApplication.ConfigSourceRelativePath);
        VerifyContent(configSourcePath, expectedConfig, "Canonical config");

        var desiredPersonality = CodexPersonalityConfig.ReadCanonical(
            expectedConfig,
            configSourcePath);
        var runtimeConfigPath = Path.Combine(
            Path.GetDirectoryName(runtimePath)
                ?? throw new InvalidOperationException("Runtime target has no parent directory."),
            "config.toml");
        var runtimeConfig = AecApplication.ReadRequiredTextFile(
            runtimeConfigPath,
            "Runtime config");
        if (CodexPersonalityConfig.ReadRuntime(runtimeConfig, runtimeConfigPath) !=
            desiredPersonality)
        {
            throw new IOException(
                "Runtime personality verification failed after initialization.");
        }
    }

    private static void EnsureGitDirectory(string repository)
    {
        var path = Path.Combine(repository, ".git");
        var directory = new DirectoryInfo(path);
        directory.Refresh();

        if (!directory.Exists || directory.LinkTarget is not null ||
            (directory.Attributes & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidOperationException($"Git did not create a valid repository: {repository}");
        }
    }

    private static BaselineSnapshot LoadBaseline(
        string repository,
        string runtimePath,
        CodexPersonality? runtimePersonality)
    {
        EnsureExactBaselineLayout(repository);
        BackupCommand.ValidateRepository(repository);
        BackupCommand.EnsureNoChangesOutsideManagedSources(repository);
        var commit = ResolveBaselineHead(
            repository,
            "Git could not resolve the initialization baseline");

        EnsureMainBranch(repository);

        var commitObject = GitRepository.ReadCommitObject(repository, commit,
            "Git could not inspect initialization history");
        EnsureRootCommit(commitObject);

        var subject = GitRepository.ReadCommitSubject(repository, commit,
            "Git could not inspect the initialization baseline subject");
        var format = subject switch
        {
            BackupCommand.CommitMessage => BaselineFormat.LegacyAgentsOnly,
            BackupCommand.OrdinaryCommitMessage => BaselineFormat.ManagedEnvironment,
            _ => throw new InvalidOperationException(
                "Initialization baseline commit subject must be " +
                $"'{BackupCommand.CommitMessage}' or " +
                $"'{BackupCommand.OrdinaryCommitMessage}'.")
        };

        var treeEntries = ReadTreeEntries(repository, commit);
        EnsureBaselineTreeShape(treeEntries, format);
        var sourceEntry = treeEntries[AecApplication.SourceRelativePath];
        var content = ReadBoundedBlob(
            repository,
            sourceEntry.ObjectId,
            "Initialization baseline canonical source");

        var runtime = AecApplication.ReadRequiredTextFile(runtimePath, "Runtime target");
        if (!runtime.AsSpan().SequenceEqual(content))
        {
            throw new InvalidOperationException(
                "Current runtime does not match the committed initialization baseline.");
        }

        var desiredPersonality = runtimePersonality ?? CodexPersonality.None;
        var configPath = Path.Combine(repository, AecApplication.ConfigSourceRelativePath);
        var workingConfig = AecApplication.ReadOptionalTextFile(configPath, "Canonical config");
        byte[] config;
        if (format == BaselineFormat.ManagedEnvironment)
        {
            config = ReadBoundedBlob(
                repository,
                treeEntries[AecApplication.ConfigSourceRelativePath].ObjectId,
                "Initialization baseline canonical config");
            var committedPersonality = CodexPersonalityConfig.ReadCanonical(config, configPath);
            if (committedPersonality != desiredPersonality)
            {
                throw new InvalidOperationException(
                    "Current runtime personality does not match the committed initialization baseline.");
            }

            if (workingConfig is null || !workingConfig.AsSpan().SequenceEqual(config))
            {
                throw new InvalidOperationException(
                    "Canonical config does not match the committed initialization baseline.");
            }
        }
        else
        {
            if (workingConfig is null)
            {
                config = CodexPersonalityConfig.PlanCanonicalUpdate(
                    content: null,
                    configPath,
                    desiredPersonality).Content;
            }
            else
            {
                // A legacy root commit has no config blob. Once a failed resume
                // has prepared one in the work tree, its exact value becomes the
                // retry checkpoint and must not silently recapture later drift.
                var pendingPersonality = CodexPersonalityConfig.ReadCanonical(
                    workingConfig,
                    configPath);
                if (pendingPersonality != desiredPersonality)
                {
                    throw new InvalidOperationException(
                        "Current runtime personality does not match the pending " +
                        "initialization config.");
                }

                config = workingConfig;
            }
        }

        var sourcePath = Path.Combine(repository, AecApplication.SourceRelativePath);
        var workingSource = AecApplication.ReadRequiredTextFile(sourcePath, "Canonical source");
        var currentCommit = ResolveBaselineHead(
            repository,
            "Git could not revalidate the initialization baseline");
        if (!string.Equals(currentCommit, commit, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Repository HEAD changed while the initialization baseline was inspected.");
        }

        EnsureMainBranch(repository);
        return new BaselineSnapshot(
            commit,
            content,
            workingSource,
            config,
            workingConfig,
            runtimePersonality);
    }

    private static void EnsureMainBranch(string repository)
    {
        var branch = GitProcess.RequireSuccess(GitRepository.InspectSymbolicHead(repository),
            "Git could not inspect the initialization branch").Output.Trim();
        if (!string.Equals(branch, "refs/heads/main", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Initialization baseline must be on branch main.");
        }
    }

    private static string ResolveBaselineHead(string repository, string failureMessage)
    {
        var commit = GitRepository.ReadVerifiedHeadCommit(repository, failureMessage);
        return commit.Length == 0
            ? throw new InvalidOperationException("Git returned an empty commit identifier.")
            : commit;
    }

    internal static void EnsureRootCommit(byte[] commitObject)
    {
        var remaining = commitObject.AsSpan();
        while (true)
        {
            var lineEnd = remaining.IndexOf((byte)'\n');
            if (lineEnd < 0)
            {
                throw new InvalidDataException(
                    "Initialization baseline has malformed commit metadata.");
            }

            var line = remaining[..lineEnd];
            if (line.Length == 0)
            {
                return;
            }

            if (line.StartsWith("parent "u8))
            {
                throw new InvalidOperationException(
                    "Initialization baseline must contain exactly one root commit.");
            }

            remaining = remaining[(lineEnd + 1)..];
        }
    }

    private static void EnsureSingleParent(
        byte[] commitObject,
        string expectedParent)
    {
        var remaining = commitObject.AsSpan();
        ReadOnlySpan<byte> actualParent = default;
        var parentCount = 0;
        while (true)
        {
            var lineEnd = remaining.IndexOf((byte)'\n');
            if (lineEnd < 0)
            {
                throw new InvalidDataException(
                    "AEC initialization commit has malformed metadata.");
            }

            var line = remaining[..lineEnd];
            if (line.Length == 0)
            {
                break;
            }

            if (line.StartsWith("parent "u8))
            {
                parentCount++;
                actualParent = line["parent "u8.Length..];
            }

            remaining = remaining[(lineEnd + 1)..];
        }

        var expectedParentBytes = System.Text.Encoding.ASCII.GetBytes(expectedParent);
        if (parentCount != 1 || !actualParent.SequenceEqual(expectedParentBytes))
        {
            throw new InvalidOperationException(
                "AEC initialization commit must have exactly one parent, its baseline commit.");
        }
    }

    internal static Dictionary<string, GitTreeEntry> ReadTreeEntries(
        string repository,
        string commit)
    {
        var tree = GitRepository.ReadRecursiveTreeEntries(repository, commit,
            "Git could not inspect the initialization baseline tree");
        var records = tree.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        var entries = new Dictionary<string, GitTreeEntry>(StringComparer.Ordinal);
        foreach (var record in records)
        {
            var tab = record.IndexOf('\t');
            var fields = tab < 0
                ? []
                : record[..tab].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var path = tab < 0 ? string.Empty : record[(tab + 1)..];
            if (fields.Length != 3 ||
                fields[0] is not ("100644" or "100755") ||
                fields[1] != "blob" ||
                fields[2].Length == 0 ||
                path.Length == 0 ||
                !entries.TryAdd(path, new GitTreeEntry(fields[2])))
            {
                throw new InvalidOperationException(
                    "Initialization history contains an invalid Git tree entry.");
            }
        }

        return entries;
    }

    private static void EnsureBaselineTreeShape(
        IReadOnlyDictionary<string, GitTreeEntry> entries,
        BaselineFormat format)
    {
        var expected = format == BaselineFormat.ManagedEnvironment
            ? new[]
            {
                AecApplication.SourceRelativePath,
                AecApplication.ConfigSourceRelativePath
            }
            : [AecApplication.SourceRelativePath];
        if (!entries.Keys.Order(StringComparer.Ordinal).SequenceEqual(
                expected.Order(StringComparer.Ordinal),
                StringComparer.Ordinal))
        {
            throw new InvalidOperationException(
                format == BaselineFormat.ManagedEnvironment
                    ? "Managed initialization baseline must commit exactly AGENTS.md and config.toml."
                    : "Legacy initialization baseline must commit only AGENTS.md.");
        }
    }

    private static void EnsureExactBaselineLayout(string repository)
    {
        AecApplication.EnsureRealDirectory(repository, "Repository");
        var gitDirectory = Path.Combine(repository, ".git");
        AecApplication.EnsureRealDirectory(gitDirectory, "Git directory");
        AecApplication.EnsureSourceDirectories(repository);

        EnsureOnlyEntries(repository, ".git", "environment");
        EnsureOnlyEntries(Path.Combine(repository, "environment"), "providers");
        var providersDirectory = Path.Combine(repository, "environment", "providers");
        var providerEntries = Directory
            .EnumerateFileSystemEntries(providersDirectory)
            .Select(Path.GetFileName)
            .Order(StringComparer.Ordinal)
            .ToArray();
        if (!providerEntries.SequenceEqual([AecIdentifiers.Codex], StringComparer.Ordinal) &&
            !providerEntries.SequenceEqual([AecIdentifiers.ChatGpt, AecIdentifiers.Codex], StringComparer.Ordinal))
        {
            throw new InvalidOperationException(
                $"Initialization baseline has unexpected entries under: {providersDirectory}");
        }

        var codexDirectory = Path.Combine(repository, "environment", "providers", AecIdentifiers.Codex);
        var codexEntries = Directory
            .EnumerateFileSystemEntries(codexDirectory)
            .Select(Path.GetFileName)
            .Order(StringComparer.Ordinal)
            .ToArray();
        var agentsOnly = new[] { "AGENTS.md" };
        var managedEnvironment = new[] { "AGENTS.md", "config.toml" };
        if (!codexEntries.SequenceEqual(agentsOnly, StringComparer.Ordinal) &&
            !codexEntries.SequenceEqual(managedEnvironment, StringComparer.Ordinal))
        {
            throw new InvalidOperationException(
                $"Initialization baseline has unexpected entries under: {codexDirectory}");
        }

        if (providerEntries.Length == 2)
        {
            var chatGptDirectory = Path.Combine(providersDirectory, AecIdentifiers.ChatGpt);
            EnsureOnlyEntries(chatGptDirectory, ChatGptInitCommand.ScaffoldFileNames);
            foreach (var fileName in ChatGptInitCommand.ScaffoldFileNames)
            {
                _ = AecApplication.ReadRequiredTextFile(
                    Path.Combine(chatGptDirectory, fileName),
                    "ChatGPT instruction file");
            }
        }

        EnsureContainedGitMetadata(repository, gitDirectory);
    }

    internal static void EnsureContainedGitMetadata(string repository, string gitDirectory)
    {
        EnsureSamePath(
            gitDirectory,
            GitRepository.ReadMetadataDirectory(repository,
                "Git could not resolve its metadata directory"),
            "Git metadata directory");

        var commonDirectory = GitRepository.ReadCommonMetadataDirectory(repository,
            "Git could not resolve its common metadata directory");
        var resolvedCommonDirectory = Path.IsPathFullyQualified(commonDirectory)
            ? commonDirectory
            : Path.GetFullPath(commonDirectory, repository);
        EnsureSamePath(gitDirectory, resolvedCommonDirectory, "Git common metadata directory");

        EnsureSamePath(
            repository,
            GitRepository.ReadWorktreeRoot(repository,
                "Git could not resolve its work tree"),
            "Git work tree");

        // A fresh AEC repository has no linked metadata; reject paths that could redirect writes.
        var pending = new Stack<DirectoryInfo>();
        pending.Push(new DirectoryInfo(gitDirectory));
        while (pending.Count > 0)
        {
            foreach (var entry in pending.Pop().EnumerateFileSystemInfos())
            {
                entry.Refresh();
                if (entry.LinkTarget is not null ||
                    (entry.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    throw new InvalidOperationException(
                        $"Initialization baseline Git metadata must not contain links: {entry.FullName}");
                }

                if (entry is DirectoryInfo child)
                {
                    pending.Push(child);
                }
            }
        }

        var alternates = Path.Combine(gitDirectory, "objects", "info", "alternates");
        if (File.Exists(alternates))
        {
            throw new InvalidOperationException(
                "Initialization baseline Git object alternates are not supported.");
        }
    }

    private static void EnsureSamePath(string expected, string actual, string label)
    {
        if (actual.Length == 0)
        {
            throw new InvalidOperationException($"{label} resolved to an empty path.");
        }

        var expectedPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(expected));
        var actualPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(actual));
        var comparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        if (!string.Equals(expectedPath, actualPath, comparison))
        {
            throw new InvalidOperationException(
                $"{label} must remain inside the selected repository.");
        }
    }

    private static void EnsureOnlyEntries(string directory, params string[] expectedNames)
    {
        var actual = Directory
            .EnumerateFileSystemEntries(directory)
            .Select(Path.GetFileName)
            .Order(StringComparer.Ordinal)
            .ToArray();
        var expected = expectedNames.Order(StringComparer.Ordinal).ToArray();
        if (!actual.SequenceEqual(expected, StringComparer.Ordinal))
        {
            throw new InvalidOperationException(
                $"Initialization baseline has unexpected entries under: {directory}");
        }
    }

    private static InvalidOperationException NotResumable(string path, Exception exception)
    {
        return new InvalidOperationException(
            $"Target directory is not empty and is not a resumable baseline-only initialization: " +
            $"{path}. {exception.Message}",
            exception);
    }

    private static InvalidOperationException NotAttachable(string path, Exception exception)
    {
        return new InvalidOperationException(
            $"Existing repository is not a valid completed AEC initialization: {path}. " +
            exception.Message,
            exception);
    }

    private static bool MatchesOptionalBytes(byte[]? current, byte[] expected)
    {
        return current is not null && current.AsSpan().SequenceEqual(expected);
    }

    private sealed record BaselineSnapshot(
        string Commit,
        byte[] Content,
        byte[] WorkingSource,
        byte[] Config,
        byte[]? WorkingConfig,
        CodexPersonality? RuntimePersonality);

    private sealed record CompletedSnapshot(
        string Commit,
        byte[] Content,
        byte[] Config,
        AecInstructionBlock.RepositoryBinding Binding);

    private sealed record InitializationHistory(string[] Commits, string? RootSubject);

    internal sealed record GitTreeEntry(string ObjectId);

    private enum BaselineFormat
    {
        LegacyAgentsOnly,
        ManagedEnvironment
    }
}
