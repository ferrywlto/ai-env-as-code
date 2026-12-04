namespace Aec;

internal static class EnrolledApplyPreflight
{
    public static IReadOnlyList<PortableApplyPreview> Read(
        string repository, string codexHome, string copilotHome)
    {
        AecApplication.EnsureNoLinksInExistingPath(repository, "Repository path");
        AecApplication.EnsureRealDirectory(repository, "Repository");
        GitRepository.ValidateRepositoryRoot(repository);
        var commit = GitRepository.ResolveHeadCommit(repository);

        var previews = new List<PortableApplyPreview>(2);
        foreach (var (provider, home, fileName) in new[]
                 {
                     (AecIdentifiers.Codex, codexHome, "AGENTS.md"),
                     (AecIdentifiers.Copilot, copilotHome, "copilot-instructions.md")
                 })
        {
            var preview = ReadProvider(repository, provider, home, fileName);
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
        string repository, string provider, string home, string fileName)
    {
        try
        {
            AecApplication.EnsureNoLinksInExistingPath(home, $"{provider} home path");
            RuntimePathGuard.EnsureRuntimeOutsideRepository(repository, home, fileName, $"{provider} runtime target");
            var runtime = AecApplication.ReadOptionalTextFile(
                Path.Combine(home, fileName), $"{provider} runtime instructions");
            if (runtime is null)
            {
                return null;
            }

            var bound = provider == AecIdentifiers.Codex
                ? AecInstructionBlock.ReadRepositoryBinding(runtime) is not null
                : CopilotInstructionBlock.ReadManagedBinding(runtime) is not null;
            return bound ? PortableApplyPreview.Create(repository, provider, home) : null;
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
