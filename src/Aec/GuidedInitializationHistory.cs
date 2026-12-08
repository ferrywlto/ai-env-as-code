using System.Text;

namespace Aec;

internal static class GuidedInitializationHistory
{
    internal const string InitialCommitSubject = "Initialize guided AEC data repository";
    private const string SharedSource = "environment/shared/instructions.md";
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    internal static bool IsGuidedRepository(string repository, string commit)
    {
        var commits = GitProcess.RunRequired(repository, "Git could not inspect guided setup history",
            "--no-replace-objects", "rev-list", "--first-parent", "--reverse", commit).Output;
        var lineEnd = commits.IndexOf('\n');
        if (lineEnd < 0)
        {
            throw new InvalidOperationException("Git returned incomplete guided setup history.");
        }

        var root = commits[..lineEnd].TrimEnd('\r');
        return GitRepository.ReadCommitSubject(repository, root, "Git could not inspect guided setup history")
            == InitialCommitSubject;
    }

    internal static void ValidateRoot(string repository, string root)
    {
        var commit = GitRepository.ReadCommitObject(repository, root, "Git could not inspect the guided setup root");
        InitCommand.EnsureRootCommit(commit);
        var entries = InitCommand.ReadTreeEntries(repository, root);
        if (entries.Keys.Any(PersonalSkillsCommand.IsCanonicalSkillFile))
        {
            PersonalSkillsCommand.ValidateSetupSkills(repository, root);
        }

        ValidateFiles(entries.Keys.Where(path => !PersonalSkillsCommand.IsCanonicalSkillFile(path)), path =>
            InitCommand.ReadBoundedBlob(repository, entries[path].ObjectId, $"guided setup file {path}"));
    }

    internal static void ValidateDraft(string repository, IReadOnlyDictionary<string, byte[]> files) =>
        ValidateFiles(files.Keys, path => files[path], repository);

    private static void ValidateFiles(
        IEnumerable<string> paths, Func<string, byte[]> read, string? repositoryPath = null)
    {
        var availablePaths = paths.ToHashSet(StringComparer.Ordinal);
        var expectedPaths = new HashSet<string>(StringComparer.Ordinal);
        var shared = ReadSource(SharedSource);
        string[] platforms = [AecIdentifiers.MacOsArm64, AecIdentifiers.WindowsX64, AecIdentifiers.LinuxArm64];
        var platform = platforms.FirstOrDefault(candidate => availablePaths.Contains(Policy(candidate)))
            ?? throw new InvalidDataException("Guided setup is missing its platform policy.");
        var policy = ReadSource(Policy(platform));

        var hasCodex = availablePaths.Contains(AecApplication.SourceRelativePath);
        var hasCopilot = availablePaths.Contains(AecApplication.CopilotSourceRelativePath);
        if (hasCodex)
        {
            var baseline = ReadFile(AecApplication.SourceRelativePath);
            var binding = AecInstructionBlock.ReadRepositoryBinding(baseline);
            if (binding is null || binding.Platform is not null || !MatchesRepository(binding.Repository))
            {
                throw new InvalidDataException("The Codex baseline must retain its AEC setup block.");
            }

            repositoryPath = binding.Repository;
            var config = ReadFile(AecApplication.ConfigSourceRelativePath);
            _ = CodexPersonalityConfig.ReadCanonical(config, AecApplication.ConfigSourceRelativePath);
            ValidateTarget(AecIdentifiers.Codex, "AGENTS.md");
        }

        if (hasCopilot)
        {
            var baseline = ReadFile(AecApplication.CopilotSourceRelativePath);
            var binding = CopilotInstructionBlock.ReadManagedBinding(baseline);
            if (binding is null || binding.Platform is not null || !MatchesRepository(binding.Repository))
            {
                throw new InvalidDataException("The Copilot baseline must retain its AEC setup block.");
            }

            ValidateTarget(AecIdentifiers.Copilot, "copilot-instructions.md");
        }

        if ((!hasCodex && !hasCopilot) || !expectedPaths.SetEquals(availablePaths))
        {
            throw new InvalidDataException("Guided setup has an unexpected canonical file layout.");
        }

        bool MatchesRepository(string binding) => repositoryPath is null ||
            AecInstructionBlock.RepositoryPathsEqual(binding, repositoryPath);

        byte[] ReadFile(string path)
        {
            expectedPaths.Add(path);
            if (!availablePaths.Contains(path))
            {
                throw new InvalidDataException($"Guided setup is missing a canonical file: {path}.");
            }

            return read(path);
        }

        string ReadSource(string path) => StrictUtf8.GetString(ReadFile(path));

        void ValidateTarget(string provider, string fileName)
        {
            var overlay = ReadSource($"environment/providers/{provider}/overlay.md");
            var path = $"environment/targets/{platform}/{provider}/{fileName}";
            var target = ReadFile(path);
            var rendered = StrictUtf8.GetBytes(InstructionSections.Render(shared, policy, overlay));
            if (!target.AsSpan().SequenceEqual(rendered))
            {
                throw new InvalidDataException($"Guided setup target does not match its authored files: {path}.");
            }
        }

        static string Policy(string platform) => $"environment/platforms/{platform}/policy.md";
    }
}
