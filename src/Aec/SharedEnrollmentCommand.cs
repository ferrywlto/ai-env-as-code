using System.Text;

namespace Aec;

// Enrollment prepares a portable repository target after ordinary init and can
// also prepare an empty policy for a platform that has never had one.
internal static class SharedEnrollmentCommand
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static int Run(
        string repository,
        string provider,
        string providerHome,
        TextWriter output)
    {
        var platform = RenderCommand.CurrentPlatform();
        var fileName = provider switch
        {
            AecIdentifiers.Codex => "AGENTS.md",
            AecIdentifiers.Copilot => "copilot-instructions.md",
            _ => throw new ArgumentException($"Unsupported enrollment provider: {provider}")
        };
        var targetRelativePath = $"environment/targets/{platform}/{provider}/{fileName}";
        var targetPath = Path.Combine(repository, targetRelativePath);
        var targetDirectory = Path.GetDirectoryName(targetPath)
            ?? throw new InvalidOperationException("Enrollment target has no parent directory.");

        AecApplication.EnsureNoLinksInExistingPath(repository, "Repository path");
        AecApplication.EnsureRealDirectory(repository, "Repository");
        AecApplication.EnsureNoLinksInExistingPath(providerHome, "Provider home path");
        AecApplication.EnsureRealDirectory(providerHome, "Provider home");
        RuntimePathGuard.EnsureRuntimeOutsideRepository(
            repository, providerHome, fileName, "Provider runtime target");
        AecApplication.EnsureNoLinksInExistingPath(targetDirectory, "Enrollment target path");
        var runtime = AecApplication.ReadRequiredTextFile(Path.Combine(providerHome, fileName),
            "Provider runtime instructions");
        ValidateRuntimeBinding(repository, provider, runtime);

        const string sharedPath = "environment/shared/instructions.md";
        var overlayPath = $"environment/providers/{provider}/overlay.md";
        var policyRelativePath = $"environment/platforms/{platform}/policy.md";
        var policyPath = Path.Combine(repository, policyRelativePath);
        var policyDirectory = Path.GetDirectoryName(policyPath)!;
        EnsureSourcesExist(repository, [sharedPath, overlayPath]);
        AecApplication.EnsureNoLinksInExistingPath(policyDirectory, "Platform policy path");
        var commit = GitRepository.ResolveHeadCommit(repository);
        var shared = ReadCommittedSource(repository, commit, sharedPath);
        var overlay = ReadCommittedSource(repository, commit, overlayPath);
        var policySnapshot = AecApplication.ReadOptionalTextFile(policyPath, "Authored platform policy");
        var prepareEmptyPolicy = policySnapshot is null or { Length: 0 } &&
            GitProcess.RunRequired(repository, "Git could not inspect platform policy history",
                "--no-replace-objects", "log", "-1", "--format=%H", commit, "--", policyRelativePath)
                .Output.Length == 0;
        if (prepareEmptyPolicy && CommittedTargetValidator.IsEnrolled(repository, commit, platform, provider))
        {
            throw new InvalidOperationException(
                $"The committed target requires a committed platform policy: {policyRelativePath}.");
        }
        if (prepareEmptyPolicy)
        {
            EnsureDraftPolicyUnchanged(repository, policyRelativePath, policyPath, policySnapshot);
        }

        var policy = prepareEmptyPolicy
            ? string.Empty
            : ReadCommittedSource(repository, commit, policyRelativePath);
        var desired = StrictUtf8.GetBytes(InstructionSections.Render(shared, policy, overlay));
        if (desired.Length > AecApplication.MaximumTextBytes)
        {
            throw new InvalidDataException($"Enrolled target exceeds 1 MiB: {targetRelativePath}");
        }

        // Allow only this target and its verified empty policy draft to be
        // uncommitted, so a repeat before the review commit is idempotent.
        var validatedCommit = InitCommand.ValidateCompletedRepositoryForEnrollment(
            repository, prepareEmptyPolicy ? [targetRelativePath, policyRelativePath] : [targetRelativePath]);
        if (!string.Equals(commit, validatedCommit, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Repository HEAD changed during enrollment preflight.");
        }

        if (provider == AecIdentifiers.Copilot)
        {
            var canonical = CommittedFileReader.ReadCommittedFile(
                repository,
                commit,
                AecApplication.CopilotSourceRelativePath,
                "Canonical Copilot instructions");
            // The selected runtime binding was checked above; this committed
            // block may still contain the first machine's checkout path.
            if (CopilotInstructionBlock.ReadRepositoryBinding(canonical) is null)
            {
                throw new InvalidDataException(
                    "Canonical Copilot instructions do not contain a supported managed AEC block.");
            }
        }

        var current = AecApplication.ReadOptionalTextFile(targetPath, "Enrolled target");
        if (current is not null && !current.AsSpan().SequenceEqual(desired))
        {
            throw new InvalidOperationException(
                $"Enrolled target differs: {targetRelativePath}. Review it and use `aec render` " +
                "for later source changes; init will not overwrite it.");
        }

        var createPolicy = prepareEmptyPolicy && policySnapshot is null;
        if (current is not null && !createPolicy)
        {
            output.WriteLine("unchanged");
            return 0;
        }

        // Recheck the inputs before creating the first target: a source or HEAD
        // change during preflight must not produce an unreviewed composition.
        if (!string.Equals(
                commit,
                GitRepository.ResolveHeadCommit(repository),
                StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Repository HEAD changed during enrollment.");
        }

        string[] committedSources = prepareEmptyPolicy
            ? [sharedPath, overlayPath]
            : [sharedPath, policyRelativePath, overlayPath];
        foreach (var relativePath in committedSources)
        {
            _ = CommittedFileReader.ReadCommittedFile(
                repository, commit, relativePath, "Authored instruction source");
        }

        if (prepareEmptyPolicy)
        {
            AecApplication.EnsureNoLinksInExistingPath(policyDirectory, "Platform policy path");
            EnsureDraftPolicyUnchanged(repository, policyRelativePath, policyPath, policySnapshot);
        }
        if (createPolicy)
        {
            Directory.CreateDirectory(policyDirectory);
            AecApplication.EnsureNoLinksInExistingPath(policyDirectory, "Platform policy path");
            AtomicFile.ReplaceIfUnchanged(policyPath, null, [], "Authored platform policy",
                UnixFileMode.UserRead | UnixFileMode.UserWrite);
            output.WriteLine($"created {policyRelativePath}");
        }

        if (current is null)
        {
            Directory.CreateDirectory(targetDirectory);
            AecApplication.EnsureNoLinksInExistingPath(targetDirectory, "Enrollment target path");
            AecApplication.EnsureRealDirectory(targetDirectory, "Enrollment target directory");
            AtomicFile.ReplaceIfUnchanged(targetPath, null, desired, "Enrolled target",
                UnixFileMode.UserRead | UnixFileMode.UserWrite);
            output.WriteLine($"enrolled {targetRelativePath}");
        }
        if (prepareEmptyPolicy)
        {
            output.WriteLine("Review and commit the platform policy and target before applying.");
        }
        return 0;
    }

    private static void EnsureDraftPolicyUnchanged(
        string repository, string relativePath, string path, byte[]? snapshot)
    {
        if (GitRepository.ReadIndexEntry(repository, relativePath,
                "Git could not inspect the platform policy index entry").Length != 0)
        {
            throw new InvalidOperationException($"Commit the staged platform policy before enrollment: {relativePath}.");
        }

        var current = AecApplication.ReadOptionalTextFile(path, "Authored platform policy");
        if ((current is null) != (snapshot is null) || current is { Length: > 0 })
        {
            throw new InvalidOperationException($"Platform policy changed during enrollment: {relativePath}.");
        }
    }

    internal static void ValidateRuntimeBinding(string repository, string provider, byte[] runtime)
    {
        var recordedRepository = provider == AecIdentifiers.Codex
            ? AecInstructionBlock.ReadRepositoryBinding(runtime)?.Repository
            : CopilotInstructionBlock.ReadRepositoryBinding(runtime);
        if (recordedRepository is null ||
            !AecInstructionBlock.RepositoryPathsEqual(recordedRepository, repository))
        {
            throw new InvalidOperationException(
                "Provider runtime instructions are not bound to the selected AEC repository. " +
                "Run ordinary provider init first.");
        }
    }

    private static void EnsureSourcesExist(string repository, string[] relativePaths)
    {
        var missing = new List<string>();
        foreach (var relativePath in relativePaths)
        {
            var path = Path.Combine(repository, relativePath);
            var directory = Path.GetDirectoryName(path)
                ?? throw new InvalidOperationException("Authored source has no parent directory.");
            AecApplication.EnsureNoLinksInExistingPath(directory, "Authored source path");
            if (AecApplication.ReadOptionalTextFile(path, "Authored source") is null)
            {
                missing.Add(relativePath);
            }
        }

        if (missing.Count != 0)
        {
            throw new InvalidOperationException(
                "Create, review, and commit these authored sources before enrollment: " +
                string.Join(", ", missing) + ". Shared means every enrolled harness; platform means " +
                "local paths or OS rules; provider means one harness's mechanics. " +
                "AEC will not split existing instructions automatically.");
        }
    }

    private static string ReadCommittedSource(string repository, string commit, string relativePath)
    {
        var bytes = CommittedFileReader.ReadCommittedFile(
            repository, commit, relativePath, "Authored instruction source");
        return StrictUtf8.GetString(bytes);
    }
}
