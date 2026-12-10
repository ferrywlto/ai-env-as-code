namespace Aec;

internal static class CopilotInitCommand
{
    public static int Run(
        string repository,
        string copilotHome,
        TextReader input,
        TextWriter output,
        string? guidedInstructionsFingerprint = null,
        string? approvedPreviousRepository = null)
    {
        AecApplication.EnsureNoLinksInExistingPath(repository, "Repository path");
        AecApplication.EnsureRealDirectory(repository, "Repository");
        GitRepository.ValidateRepositoryRoot(repository);
        AecApplication.EnsureNoLinksInExistingPath(copilotHome, "Copilot home path");
        AecApplication.EnsureRealDirectory(copilotHome, "Copilot home");
        RuntimePathGuard.EnsureRuntimeOutsideRepository(
            repository,
            copilotHome,
            "copilot-instructions.md",
            "Copilot runtime target");

        var platform = RenderCommand.CurrentPlatform();
        var head = GitRepository.InspectOptionalHeadCommit(repository);
        if (head.ExitCode is not (0 or 1))
        {
            throw new InvalidOperationException(
                $"Git could not inspect committed HEAD (exit code {head.ExitCode}).");
        }

        var commit = head.ExitCode == 0 ? head.Output.Trim() : null;
        if (commit is not null && GuidedInitializationHistory.IsGuidedRepository(repository, commit))
        {
            var validated = InitCommand.ValidateCompletedRepositoryForEnrollment(repository,
                AecApplication.CopilotSourceRelativePath);
            if (!string.Equals(commit, validated, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Repository HEAD changed during Copilot attachment.");
            }
        }
        else
        {
            AecApplication.EnsureSourceDirectories(repository);
        }

        if (commit is not null && CommittedTargetValidator.IsEnrolled(repository, commit, platform, AecIdentifiers.Copilot))
        {
            return AttachEnrolledRepository(
                repository, copilotHome, input, commit, platform, output,
                guidedInstructionsFingerprint, approvedPreviousRepository);
        }

        var runtimePath = Path.Combine(copilotHome, "copilot-instructions.md");
        var canonicalPath = Path.Combine(repository, AecApplication.CopilotSourceRelativePath);
        var providerDirectory = Path.GetDirectoryName(canonicalPath)
            ?? throw new InvalidOperationException("Canonical Copilot instructions have no provider directory.");

        PreflightProviderDirectory(providerDirectory);
        var runtime = AecApplication.ReadOptionalTextFile(runtimePath, "Copilot runtime instructions");
        var canonical = AecApplication.ReadOptionalTextFile(
            canonicalPath,
            "Canonical Copilot instructions");

        byte[] desired;
        string? expectedCommit = null;
        var changesBinding = false;
        if (canonical is null)
        {
            // The first provider initialization captures the local file before
            // adding guidance, mirroring Codex's initial AEC block lifecycle.
            desired = CopilotInstructionBlock.Merge(runtime ?? [], repository);
        }
        else
        {
            var binding = CopilotInstructionBlock.ReadRepositoryBinding(canonical)
                ?? throw new InvalidDataException(
                    "Canonical Copilot instructions do not contain a supported managed AEC block.");
            var runtimeBinding = runtime is null ? null : CopilotInstructionBlock.ReadRepositoryBinding(runtime);
            var existingRepository = runtimeBinding ?? binding;
            changesBinding = !AecInstructionBlock.RepositoryPathsEqual(existingRepository, repository);
            var canonicalPathMatches = AecInstructionBlock.RepositoryPathsEqual(binding, repository);
            desired = canonicalPathMatches ? canonical : CopilotInstructionBlock.RebindRepository(canonical, repository);
            if (!canonicalPathMatches || changesBinding)
            {
                // A pulled checkout retains the original machine's canonical path.
                // Bind this machine's runtime only; never commit a path-only change.
                expectedCommit = GitRepository.ResolveHeadCommit(repository);
                var committed = CommittedFileReader.ReadCommittedFile(
                    repository,
                    expectedCommit,
                    AecApplication.CopilotSourceRelativePath,
                    "Canonical Copilot instructions");
                if (!canonical.AsSpan().SequenceEqual(committed))
                {
                    throw new InvalidOperationException(
                        "Canonical Copilot instructions changed before local path attachment.");
                }
                if (changesBinding)
                {
                    if (!LocalRepositoryBinding.ConfirmChange(existingRepository, repository, input, output))
                    {
                        return 1;
                    }
                    LocalRepositoryBinding.EnsureUnchanged(repository, expectedCommit, runtimePath, runtime);
                }
            }
        }

        // Preflight every mutable target before the skill installation can make a
        // visible change. An existing custom skill is rejected rather than replaced.
        var skillChanged = AecSkillInstaller.InstallCopilot(copilotHome);
        var sourceChanged = canonical is null;
        if (sourceChanged)
        {
            Directory.CreateDirectory(providerDirectory);
            AecApplication.EnsureRealDirectory(providerDirectory, "Copilot provider directory");
            AtomicFile.WriteNew(canonicalPath, desired, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        var runtimeChanged = runtime is null || !runtime.AsSpan().SequenceEqual(desired);
        if (runtimeChanged)
        {
            AtomicFile.ReplaceIfUnchanged(
                runtimePath,
                runtime,
                desired,
                "Copilot runtime instructions",
                UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        VerifyResult(canonicalPath, runtimePath, canonical ?? desired, desired);
        if (expectedCommit is not null &&
            !string.Equals(expectedCommit, GitRepository.ResolveHeadCommit(repository),
                StringComparison.Ordinal))
        {
            throw new IOException("Repository HEAD changed during Copilot attachment.");
        }
        if (changesBinding)
        {
            LocalRepositoryBinding.WriteChanged(repository, output);
        }
        else
        {
            output.WriteLine(sourceChanged || runtimeChanged || skillChanged ? "initialized" : "unchanged");
        }
        return 0;
    }

    private static int AttachEnrolledRepository(
        string repository,
        string copilotHome,
        TextReader input,
        string commit,
        string platform,
        TextWriter output,
        string? guidedInstructionsFingerprint,
        string? approvedPreviousRepository)
    {
        var canonical = CommittedFileReader.ReadCommittedFile(
            repository, commit, AecApplication.CopilotSourceRelativePath,
            "Canonical Copilot instructions");
        var canonicalBinding = CopilotInstructionBlock.ReadManagedBinding(canonical)
            ?? throw new InvalidDataException(
                "Canonical Copilot instructions do not contain a supported managed AEC block.");
        var target = CommittedTargetValidator.Read(repository, platform, AecIdentifiers.Copilot);
        var runtimePath = Path.Combine(copilotHome, "copilot-instructions.md");
        var runtime = AecApplication.ReadOptionalTextFile(
            runtimePath, "Copilot runtime instructions");
        var runtimeBinding = runtime is null
            ? null
            : CopilotInstructionBlock.ReadManagedBinding(runtime);
        var locallyBound = runtimeBinding is not null &&
            AecInstructionBlock.RepositoryPathsEqual(runtimeBinding.Repository, repository);
        if (locallyBound && runtimeBinding!.Platform is not null &&
            !string.Equals(runtimeBinding.Platform, platform, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Copilot runtime instructions are bound to a different AEC platform.");
        }
        var alreadyAttached = locallyBound && runtimeBinding!.Platform is not null;
        if (!alreadyAttached && guidedInstructionsFingerprint is not null)
        {
            GuidedInitCommand.EnsureCapturedInstructions(repository, AecIdentifiers.Copilot,
                runtimePath, runtime, guidedInstructionsFingerprint, canonical);
        }

        var existingRepository = runtimeBinding?.Repository ?? canonicalBinding.Repository;
        var changesBinding = !AecInstructionBlock.RepositoryPathsEqual(existingRepository, repository);
        if (changesBinding)
        {
            if (!LocalRepositoryBinding.ConfirmChange(
                    existingRepository, repository, input, output, approvedPreviousRepository))
            {
                return 1;
            }
            LocalRepositoryBinding.EnsureUnchanged(repository, commit, runtimePath, runtime);
        }

        // An already-portable local runtime is owned by status/apply. Only a
        // missing or legacy runtime needs an attachment write from this target.
        if (alreadyAttached)
        {
            var installed = AecSkillInstaller.InstallCopilot(copilotHome);
            VerifyEnrolledInputs(repository, commit, platform, canonical, target);
            output.WriteLine(installed ? "initialized" : "unchanged");
            return 0;
        }

        var desired = CopilotInstructionBlock.MergeForPortableTarget(
            target, repository, platform);
        var skillChanged = AecSkillInstaller.InstallCopilot(copilotHome);
        VerifyEnrolledInputs(repository, commit, platform, canonical, target);
        var runtimeChanged = runtime is null || !runtime.AsSpan().SequenceEqual(desired);
        if (runtimeChanged)
        {
            AtomicFile.ReplaceIfUnchanged(
                runtimePath, runtime, desired, "Copilot runtime instructions",
                UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        VerifyEnrolledInputs(repository, commit, platform, canonical, target);
        if (!AecApplication.ReadRequiredTextFile(runtimePath, "Copilot runtime instructions")
                .AsSpan().SequenceEqual(desired))
        {
            throw new IOException("Copilot runtime verification failed after enrolled init.");
        }

        if (changesBinding)
        {
            LocalRepositoryBinding.WriteChanged(repository, output);
        }
        else
        {
            output.WriteLine(skillChanged || runtimeChanged ? "initialized" : "unchanged");
        }
        return 0;
    }

    private static void VerifyEnrolledInputs(
        string repository,
        string commit,
        string platform,
        byte[] canonical,
        byte[] target)
    {
        if (!string.Equals(commit, GitRepository.ResolveHeadCommit(repository),
                StringComparison.Ordinal) ||
            !CommittedFileReader.ReadCommittedFile(
                repository, commit, AecApplication.CopilotSourceRelativePath,
                "Canonical Copilot instructions").AsSpan().SequenceEqual(canonical) ||
            !CommittedTargetValidator.Read(repository, platform, AecIdentifiers.Copilot)
                .AsSpan().SequenceEqual(target))
        {
            throw new InvalidOperationException(
                "Committed Copilot instructions changed during enrolled init.");
        }
    }

    private static void PreflightProviderDirectory(string path)
    {
        AecApplication.EnsureNoLinksInExistingPath(path, "Copilot provider path");
        if (Directory.Exists(path))
        {
            AecApplication.EnsureRealDirectory(path, "Copilot provider directory");
            return;
        }

        if (File.Exists(path))
        {
            throw new InvalidOperationException($"Copilot provider path must be a directory: {path}");
        }
    }

    private static void VerifyResult(
        string canonicalPath,
        string runtimePath,
        byte[] expectedCanonical,
        byte[] expectedRuntime)
    {
        var canonical = AecApplication.ReadRequiredTextFile(
            canonicalPath,
            "Canonical Copilot instructions");
        var runtime = AecApplication.ReadRequiredTextFile(
            runtimePath,
            "Copilot runtime instructions");
        if (!canonical.AsSpan().SequenceEqual(expectedCanonical) ||
            !runtime.AsSpan().SequenceEqual(expectedRuntime))
        {
            throw new IOException("Copilot initialization verification failed.");
        }
    }
}
