namespace Aec;

internal static class EnrolledApplyPreflight
{
    public static IReadOnlyList<PortableApplyPreview> Read(
        string repository, string codexHome, string copilotHome,
        IReadOnlyCollection<string>? selectedProviders = null, string? expectedCommit = null)
    {
        AecApplication.EnsureNoLinksInExistingPath(repository, "Repository path");
        AecApplication.EnsureRealDirectory(repository, "Repository");
        GitRepository.ValidateRepositoryRoot(repository);
        var commit = GitRepository.ResolveHeadCommit(repository);
        if (expectedCommit is not null)
        {
            RequireSameCommit(expectedCommit, commit);
        }

        var previews = new List<PortableApplyPreview>(2);
        foreach (var (provider, home, fileName) in new[]
                 {
                     (AecIdentifiers.Codex, codexHome, "AGENTS.md"),
                     (AecIdentifiers.Copilot, copilotHome, "copilot-instructions.md")
                 })
        {
            if (selectedProviders is not null && !selectedProviders.Contains(provider))
            {
                continue;
            }

            var preview = ReadProvider(repository, commit, provider, home, fileName,
                required: selectedProviders is not null);
            if (preview is null)
            {
                continue;
            }

            RequireSameCommit(commit, preview.Snapshot.Commit);
            previews.Add(preview);
        }

        RequireSameCommit(commit, GitRepository.ResolveHeadCommit(repository));
        return previews;
    }

    private static PortableApplyPreview? ReadProvider(
        string repository, string commit, string provider, string home, string fileName, bool required)
    {
        try
        {
            if (required)
            {
                return PortableApplyPreview.Create(repository, provider, home);
            }

            AecApplication.EnsureNoLinksInExistingPath(home, $"{provider} home path");
            RuntimePathGuard.EnsureRuntimeOutsideRepository(repository, home, fileName, $"{provider} runtime target");
            var runtime = AecApplication.ReadOptionalTextFile(
                Path.Combine(home, fileName), $"{provider} runtime instructions");
            if (runtime is null)
            {
                return null;
            }

            var binding = provider == AecIdentifiers.Codex
                ? AecInstructionBlock.ReadRepositoryBinding(runtime)?.Repository
                : CopilotInstructionBlock.ReadManagedBinding(runtime)?.Repository;
            if (binding is null)
            {
                return null;
            }

            if (!AecInstructionBlock.RepositoryPathsEqual(binding, repository) &&
                GuidedInitializationHistory.IsGuidedRepository(repository, commit) &&
                !CommittedTargetValidator.IsEnrolled(repository, commit, RenderCommand.CurrentPlatform(), provider))
            {
                return null;
            }

            return PortableApplyPreview.Create(repository, provider, home);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                          InvalidOperationException or InvalidDataException or ArgumentException)
        {
            throw new InvalidOperationException($"{provider} apply preflight failed. {exception.Message}", exception);
        }
    }

    private static void RequireSameCommit(string expected, string actual)
    {
        if (!string.Equals(expected, actual, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Repository HEAD changed during apply preflight.");
        }
    }
}
