namespace Aec;

internal static class LocalRepositoryBinding
{
    internal static bool ConfirmChange(string existing, string selected, TextReader input, TextWriter output,
        string? approvedPreviousRepository = null)
    {
        if (approvedPreviousRepository is not null &&
            AecInstructionBlock.RepositoryPathsEqual(existing, approvedPreviousRepository))
        {
            return true;
        }

        output.WriteLine($"AEC was bound to {existing}, do you want to use {selected} for this local setup? [yes/no]");
        output.Flush();
        return string.Equals(input.ReadLine()?.Trim(), "yes", StringComparison.OrdinalIgnoreCase);
    }

    internal static void WriteChanged(string repository, TextWriter output) =>
        output.WriteLine($"This machine is now bound to the AEC data repository at {repository}.");

    internal static void EnsureUnchanged(string repository, string commit, string runtimePath, byte[]? snapshot)
    {
        var current = AecApplication.ReadOptionalTextFile(runtimePath, "Runtime instructions");
        if ((current is null) != (snapshot is null) || !current.AsSpan().SequenceEqual(snapshot))
        {
            throw new InvalidOperationException("Runtime instructions changed while confirming the local repository path.");
        }

        if (!string.Equals(commit, GitRepository.ResolveHeadCommit(repository), StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Repository HEAD changed while confirming the local repository path.");
        }
    }
}
