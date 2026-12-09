using System.Text;

namespace Aec;

internal static class PersonalSkillsCommand
{
    internal const string CanonicalDirectory = "environment/skills";
    private const string Manifest = "SKILL.md";
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    internal static int Run(
        string command, string repository, string codexHome, string copilotHome, TextReader input, TextWriter output)
    {
        AecApplication.EnsureNoLinksInExistingPath(repository, "Data repository");
        GitRepository.ValidateRepositoryRoot(repository);
        var commit = GitRepository.ResolveHeadCommit(repository);
        var codex = FindSkillRoot(codexHome, "Codex", output);
        var copilot = FindSkillRoot(copilotHome, "Copilot", output);
        if (command == "audit")
        {
            var enrolled = ReadCommittedSkills(repository, commit);
            var codexComplete = SkillDependencyAudit.Run("Codex", codex, enrolled.Keys, output);
            var copilotComplete = SkillDependencyAudit.Run("Copilot", copilot, enrolled.Keys, output);
            return codexComplete && copilotComplete ? 0 : 1;
        }

        if (codex is null && copilot is null)
        {
            output.WriteLine("unchanged");
            return 0;
        }

        RequireSeparateRoots(repository, codex is null ? null : codexHome, copilot is null ? null : copilotHome);
        var canonical = ReadCommittedSkills(repository, commit);
        if (command == "apply")
        {
            Apply(repository, commit, canonical, codex, copilot, input, output);
            return 0;
        }

        CheckSkillRoot(Path.Combine(repository, CanonicalDirectory));
        CheckIndex(repository, commit);
        var changes = PlanBackup(repository, canonical, codex, copilot, input, output);
        if (changes.Count == 0)
        {
            output.WriteLine("unchanged");
            return 0;
        }

        Publish(changes, () =>
        {
            RequireHead(repository, commit);
            CheckIndex(repository, commit);
        }, output);

        output.WriteLine($"Prepared {changes.Count} skill(s). Review and commit {CanonicalDirectory}.");
        return 0;
    }

    internal static void CaptureSetupDraft(string repository, string? codexHome, string? copilotHome,
        TextReader input, TextWriter output, Action? prepareRepository)
    {
        var codex = codexHome is null ? null : FindSkillRoot(codexHome, "Codex", output);
        var copilot = copilotHome is null ? null : FindSkillRoot(copilotHome, "Copilot", output);
        RequireSeparateRoots(repository, codex is null ? null : codexHome, copilot is null ? null : copilotHome);
        CheckSkillRoot(Path.Combine(repository, CanonicalDirectory));
        var changes = PlanBackup(repository, new(StringComparer.Ordinal), codex, copilot, input, output);
        prepareRepository?.Invoke();
        Publish(changes, () =>
        {
            if (GitRepository.InspectOptionalHeadCommit(repository, ignoreReplacementObjects: true).ExitCode != 1)
            {
                throw new InvalidOperationException("Repository HEAD changed during setup. Rerun aec init.");
            }
        }, output);
    }

    internal static Dictionary<string, SkillFile> ReadSetupDraft(string repository)
    {
        var root = Path.Combine(repository, CanonicalDirectory);
        CheckSkillRoot(root);
        Dictionary<string, SkillFile> files = new(StringComparer.Ordinal);
        if (!Directory.Exists(root))
        {
            if (File.Exists(root))
            {
                throw new InvalidDataException($"Expected a canonical skills directory: {root}");
            }

            return files;
        }

        foreach (var path in Directory.EnumerateFileSystemEntries(root).Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(path);
            CheckName(name);
            var skill = ReadSkill(path) ??
                throw new InvalidDataException($"Expected a canonical skill directory: {path}");
            CheckManifest(name, skill);
            _ = Render(skill, codex: true);
            foreach (var (relativePath, file) in skill.Files)
            {
                files.Add($"{CanonicalDirectory}/{name}/{relativePath}", file);
            }
        }

        return files;
    }

    internal static bool IsCanonicalSkillFile(string path) =>
        path.StartsWith(CanonicalDirectory + "/", StringComparison.Ordinal);

    internal static void ValidateSetupSkills(string repository, string commit) =>
        _ = ReadCommittedSkills(repository, commit);

    internal static void ApplySetupSkills(string repository, string commit, string? codexHome, string? copilotHome,
        TextReader input, TextWriter output)
    {
        RequireHead(repository, commit);
        var canonical = ReadCommittedSkills(repository, commit);
        if (canonical.Count == 0)
        {
            return;
        }

        var codex = codexHome is null ? null : FindSkillRoot(codexHome, "Codex", output);
        var copilot = copilotHome is null ? null : FindSkillRoot(copilotHome, "Copilot", output);
        RequireSeparateRoots(repository, codex is null ? null : codexHome, copilot is null ? null : copilotHome);
        Apply(repository, commit, canonical, codex, copilot, input, output);
    }

    private static void Apply(string repository, string commit, Dictionary<string, Skill> canonical,
        string? codex, string? copilot, TextReader input, TextWriter output)
    {
        var changes = PlanApply(canonical, codex, copilot, input, output);
        if (changes.Count == 0)
        {
            output.WriteLine("unchanged");
            return;
        }

        Publish(changes, () => RequireHead(repository, commit), output);
        output.WriteLine($"Applied {changes.Count} skill installation(s).");
    }

    private static void RequireHead(string repository, string commit)
    {
        if (GitRepository.ResolveHeadCommit(repository) != commit)
        {
            throw new InvalidOperationException("Git HEAD changed while planning the skill operation. Run it again.");
        }
    }

    private static List<Change> PlanBackup(
        string repository, Dictionary<string, Skill> canonical,
        string? codex, string? copilot, TextReader input, TextWriter output)
    {
        var codexSkills = ReadRuntimeSkills(codex);
        var copilotSkills = ReadRuntimeSkills(copilot);
        var root = Path.Combine(repository, CanonicalDirectory);
        List<Change> changes = [];
        foreach (var name in codexSkills.Keys.Union(copilotSkills.Keys).Order(StringComparer.Ordinal))
        {
            codexSkills.TryGetValue(name, out var codexCopy);
            copilotSkills.TryGetValue(name, out var copilotCopy);
            canonical.TryGetValue(name, out var committed);
            var fromCodex = codexCopy is not null;
            if (codexCopy is not null && copilotCopy is not null)
            {
                if (committed is not null &&
                    Matches(codexCopy, Render(committed, codex: true)) &&
                    Matches(copilotCopy, Render(committed, codex: false)))
                {
                    continue;
                }

                output.WriteLine($"Both harnesses have a skill named {name}.");
                output.WriteLine($"  codex   {Path.Combine(codex!, name)}");
                output.WriteLine($"  copilot {Path.Combine(copilot!, name)}");
                output.Write("Keep which copy? [codex/copilot] ");
                output.Flush();
                fromCodex = input.ReadLine()?.Trim().ToLowerInvariant() switch
                {
                    "codex" => true,
                    "copilot" => false,
                    _ => throw new InvalidOperationException($"No source was selected for {name}. Backup stopped.")
                };
            }

            var source = (fromCodex ? codexCopy : copilotCopy)!;
            var sourcePath = Path.Combine((fromCodex ? codex : copilot)!, name);
            Skill desired;
            try
            {
                desired = ConvertFiles(source, PersonalSkillPolicy.Capture(Bytes(source), fromCodex));
            }
            catch (InvalidDataException error)
            {
                throw new InvalidDataException($"Cannot back up {sourcePath}. {error.Message}", error);
            }

            var destination = Path.Combine(root, name);
            var current = ReadSkill(destination);
            if (Matches(current, desired))
            {
                continue;
            }

            if (!Matches(current, committed))
            {
                throw new InvalidOperationException($"Canonical skill has uncommitted changes: {destination}");
            }

            changes.Add(new(destination, current, desired, sourcePath, source));
        }

        return changes;
    }

    private static List<Change> PlanApply(
        Dictionary<string, Skill> canonical, string? codex, string? copilot, TextReader input, TextWriter output)
    {
        List<Change> changes = [];
        foreach (var (name, skill) in canonical.OrderBy(entry => entry.Key, StringComparer.Ordinal))
        {
            if (codex is not null)
            {
                AddInstallation(Path.Combine(codex, name), Render(skill, codex: true));
            }
            if (copilot is not null)
            {
                AddInstallation(Path.Combine(copilot, name), Render(skill, codex: false));
            }
        }

        var replacements = changes.Where(change => change.Before is not null).ToArray();
        if (replacements.Length != 0)
        {
            output.WriteLine("Apply will replace the following skill directories:");
            foreach (var change in replacements)
            {
                output.WriteLine($"  {change.Destination}");
            }

            output.Write("Apply these skill changes? [yes/no] ");
            output.Flush();
            if (!string.Equals(input.ReadLine()?.Trim(), "yes", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Apply cancelled.");
            }
        }

        return changes;

        void AddInstallation(string destination, Skill desired)
        {
            var current = ReadSkill(destination);
            if (current is not null)
            {
                CheckManifest(Path.GetFileName(destination), current);
            }
            if (!Matches(current, desired))
            {
                changes.Add(new(destination, current, desired));
            }
        }
    }

    private static void CheckIndex(string repository, string commit)
    {
        var result = GitRepository.CompareStagedPathsToCommit(repository, commit, CanonicalDirectory);
        if (result.ExitCode == 1)
        {
            throw new InvalidOperationException($"Review staged changes in {CanonicalDirectory} before backing up.");
        }

        GitProcess.RequireSuccess(result, "Could not check staged canonical skills");
    }

    private static Dictionary<string, Skill> ReadCommittedSkills(string repository, string commit)
    {
        var tree = StrictUtf8.GetString(GitProcess.RunRequiredBytes(repository, "Could not list canonical skills",
            "--no-replace-objects", "ls-tree", "-r", "-t", "-z", commit, "--", CanonicalDirectory));
        Dictionary<string, Skill> skills = new(StringComparer.Ordinal);
        HashSet<string> portablePaths = new(StringComparer.OrdinalIgnoreCase);
        foreach (var record in tree.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            var boundary = record.IndexOf('\t');
            if (boundary < 0)
            {
                throw new InvalidDataException("Git returned an invalid canonical skills tree.");
            }

            var path = record[(boundary + 1)..];
            var fields = record[..boundary].Split(' ');
            var directory = fields is ["040000", "tree", _];
            if (path == "environment" && directory)
            {
                continue;
            }
            if (fields.Length != 3 ||
                !portablePaths.Add(path.Normalize()) ||
                (path != CanonicalDirectory && !path.StartsWith(CanonicalDirectory + "/", StringComparison.Ordinal)))
            {
                throw new InvalidDataException($"Invalid canonical skills tree entry: {path}");
            }

            if (path == CanonicalDirectory && directory)
            {
                continue;
            }
            if (path == CanonicalDirectory || (!directory && fields is not [("100644" or "100755"), "blob", _]))
            {
                throw new InvalidDataException($"Expected regular skill files and directories in Git: {path}");
            }

            var relativePath = path[(CanonicalDirectory.Length + 1)..];
            CheckPortablePath(relativePath);
            var slash = relativePath.IndexOf('/');
            var name = slash < 0 ? relativePath : relativePath[..slash];
            CheckName(name);
            if (slash < 0 && !directory)
            {
                throw new InvalidDataException($"Expected a skill directory in Git: {path}");
            }
            if (!skills.TryGetValue(name, out var skill))
            {
                skill = new();
                skills.Add(name, skill);
            }
            if (!directory)
            {
                skill.Files.Add(relativePath[(slash + 1)..], new(
                    GitRepository.ReadBlob(repository, fields[2], $"Could not read committed skill file {path}"),
                    fields[0] == "100755"));
            }
        }

        foreach (var (name, skill) in skills)
        {
            CheckManifest(name, skill);
        }
        return skills;
    }

    private static Dictionary<string, Skill> ReadRuntimeSkills(string? root)
    {
        Dictionary<string, Skill> skills = new(StringComparer.Ordinal);
        if (root is null)
        {
            return skills;
        }

        foreach (var path in Directory.EnumerateDirectories(root))
        {
            var name = Path.GetFileName(path);
            if (name.StartsWith('.') || name.Equals("aec", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            AecApplication.EnsureNoLinksInExistingPath(path, "Personal skill directory");
            if (!File.Exists(Path.Combine(path, Manifest)) && new FileInfo(Path.Combine(path, Manifest)).LinkTarget is null)
            {
                continue;
            }

            CheckName(name);
            var skill = ReadSkill(path)!;
            CheckManifest(name, skill);
            skills.Add(name, skill);
        }

        return skills;
    }

    private static Skill? ReadSkill(string path)
    {
        AecApplication.EnsureNoLinksInExistingPath(path, "Personal skill path");
        if (!Directory.Exists(path))
        {
            return null;
        }

        Skill skill = new();
        HashSet<string> portablePaths = new(StringComparer.OrdinalIgnoreCase);
        ReadEntries(path);
        return skill;

        void ReadEntries(string directory)
        {
            foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
            {
                var relative = Path.GetRelativePath(path, entry).Replace(Path.DirectorySeparatorChar, '/');
                CheckPortablePath(relative);
                if (!portablePaths.Add(relative.Normalize()))
                {
                    throw new InvalidDataException($"Skill contains conflicting portable paths: {entry}");
                }

                var info = new FileInfo(entry);
                if (info.LinkTarget is not null || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    throw new InvalidDataException($"Skill entries must not be linked: {entry}");
                }
                if ((info.Attributes & FileAttributes.Directory) != 0)
                {
                    ReadEntries(entry);
                    continue;
                }

                var executable = !OperatingSystem.IsWindows() &&
                    (File.GetUnixFileMode(entry) & UnixFileMode.UserExecute) != 0;
                skill.Files.Add(relative, new(info.Length == 0 ? [] : File.ReadAllBytes(entry), executable));
            }
        }
    }

    private static void CheckManifest(string name, Skill skill)
    {
        if (!skill.Files.TryGetValue(Manifest, out var manifest) ||
            PersonalSkillPolicy.GetName(manifest.Bytes) != name)
        {
            throw new InvalidDataException($"Skill directory '{name}' must have a {Manifest} with the same name.");
        }
    }

    private static void CheckName(string name)
    {
        if (name.Length is < 1 or > 64 || name.StartsWith('-') || name.EndsWith('-') ||
            name.Contains("--", StringComparison.Ordinal) || name == "aec" ||
            name.Any(character => character is not (>= 'a' and <= 'z' or >= '0' and <= '9' or '-')))
        {
            throw new InvalidDataException($"Invalid or reserved personal skill name: {name}");
        }
    }

    private static void CheckPortablePath(string path)
    {
        foreach (var component in path.Split('/'))
        {
            if (component.Length == 0 || component.EndsWith('.') || component.EndsWith(' ') ||
                component.Equals(".git", StringComparison.OrdinalIgnoreCase) ||
                component.Any(character => char.IsControl(character) || "\\:*?\"<>|".Contains(character)))
            {
                throw new InvalidDataException($"Invalid portable skill path: {path}");
            }
        }
    }

    private static void RequireSeparateRoots(params string?[] roots)
    {
        var normalized = roots.OfType<string>()
            .Select(root => Path.TrimEndingDirectorySeparator(Path.GetFullPath(root))).ToArray();
        foreach (var root in normalized)
        {
            if (normalized.Count(other => string.Equals(root, other, StringComparison.OrdinalIgnoreCase)) > 1 ||
                normalized.Any(other => other.StartsWith(
                    Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException("The data repository and participating harness homes must be separate directories.");
            }
        }
    }

    private static string? FindSkillRoot(string home, string harness, TextWriter output)
    {
        var root = Path.Combine(home, "skills");
        CheckSkillRoot(root);
        if (Directory.Exists(root))
        {
            return root;
        }

        output.WriteLine($"Skipping {harness}: skills directory does not exist: {root}");
        return null;
    }

    private static void CheckSkillRoot(string root)
    {
        AecApplication.EnsureNoLinksInExistingPath(root, "Skills directory");
        if (Directory.Exists(root) && Directory.EnumerateDirectories(root, ".aec-skills-*").FirstOrDefault() is { } stage)
        {
            throw new InvalidOperationException($"An interrupted skill operation left temporary files at {stage}. Review them before retrying.");
        }
    }

    private static Skill Render(Skill skill, bool codex) =>
        ConvertFiles(skill, PersonalSkillPolicy.Render(Bytes(skill), codex));

    private static Dictionary<string, byte[]> Bytes(Skill skill) =>
        skill.Files.ToDictionary(entry => entry.Key, entry => entry.Value.Bytes, StringComparer.Ordinal);

    private static Skill ConvertFiles(Skill original, IReadOnlyDictionary<string, byte[]> files)
    {
        Skill result = new();
        foreach (var (path, bytes) in files)
        {
            var executable = original.Files.TryGetValue(path, out var file) && file.Executable;
            result.Files.Add(path, new(bytes, executable));
        }
        return result;
    }

    private static bool Matches(Skill? actual, Skill? expected) =>
        actual is null || expected is null
            ? actual is null && expected is null
            : actual.Files.Count == expected.Files.Count && expected.Files.All(entry =>
                actual.Files.TryGetValue(entry.Key, out var file) &&
                (OperatingSystem.IsWindows() || file.Executable == entry.Value.Executable) &&
                file.Bytes.AsSpan().SequenceEqual(entry.Value.Bytes));

    private static void Publish(List<Change> changes, Action verifyRepository, TextWriter output)
    {
        List<PreparedChange> prepared = [];
        try
        {
            foreach (var change in changes)
            {
                var parent = Path.GetDirectoryName(change.Destination)!;
                AecApplication.EnsureNoLinksInExistingPath(parent, "Skill destination");
                if (change.BackupSource is null)
                {
                    AecApplication.EnsureRealDirectory(parent, "Harness skills directory");
                }
                var name = Path.GetFileName(change.Destination);
                var stage = new PreparedChange(change, Path.Combine(parent, $".aec-skills-{name}-{Guid.NewGuid():N}"));
                prepared.Add(stage);
                Directory.CreateDirectory(stage.Next);
                foreach (var (relativePath, file) in change.After.Files)
                {
                    var path = Path.Combine(stage.Next, relativePath);
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    var mode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
                    if (file.Executable)
                    {
                        mode |= UnixFileMode.UserExecute;
                    }
                    AtomicFile.WriteNew(path, file.Bytes, mode);
                }
                RequireUnchanged(stage.Next, change.After);
            }

            verifyRepository();
            foreach (var change in changes)
            {
                RequireUnchanged(change.Destination, change.Before);
                if (change.BackupSource is not null)
                {
                    RequireUnchanged(change.BackupSource, change.SourceSnapshot);
                }
            }

            foreach (var stage in prepared)
            {
                var change = stage.Change;
                RequireUnchanged(change.Destination, change.Before);
                if (change.Before is not null)
                {
                    Directory.Move(change.Destination, stage.Previous);
                    stage.Saved = true;
                    RequireUnchanged(stage.Previous, change.Before);
                }
                Directory.Move(stage.Next, change.Destination);
                stage.Installed = true;
            }

            foreach (var stage in prepared.Where(stage => stage.Saved))
            {
                RequireUnchanged(stage.Previous, stage.Change.Before);
            }
        }
        catch (Exception failure)
        {
            List<string> recovery = [];
            for (var index = prepared.Count - 1; index >= 0; index--)
            {
                var stage = prepared[index];
                if (!stage.Installed && !stage.Saved)
                {
                    continue;
                }

                stage.Keep = true;
                try
                {
                    var destination = stage.Change.Destination;
                    RequireUnchanged(destination, stage.Installed ? stage.Change.After : null);
                    if (stage.Installed)
                    {
                        Directory.Move(destination, stage.Next);
                    }
                    if (stage.Saved)
                    {
                        Directory.Move(stage.Previous, destination);
                    }
                    stage.Keep = false;
                }
                catch (Exception error) when
                    (error is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException)
                {
                    recovery.Add($"{stage.Directory} ({error.Message})");
                }
            }

            if (recovery.Count != 0)
            {
                throw new IOException(
                    $"{failure.Message} Automatic recovery could not restore every location. Inspect {string.Join(", ", recovery)}.",
                    failure);
            }
            throw;
        }
        finally
        {
            foreach (var stage in prepared.Where(stage => !stage.Keep && Directory.Exists(stage.Directory)))
            {
                try
                {
                    Directory.Delete(stage.Directory, recursive: true);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    output.WriteLine($"Warning: could not remove temporary skill files at {stage.Directory}. {error.Message}");
                }
            }
        }
    }

    private static void RequireUnchanged(string path, Skill? expected)
    {
        if (!Matches(ReadSkill(path), expected))
        {
            throw new IOException($"Skill directory changed during the operation: {path}. Run the command again.");
        }
    }

    private sealed record Skill
    {
        internal Dictionary<string, SkillFile> Files { get; } = new(StringComparer.Ordinal);
    }

    internal sealed record SkillFile(byte[] Bytes, bool Executable);
    private sealed record Change(
        string Destination, Skill? Before, Skill After, string? BackupSource = null, Skill? SourceSnapshot = null);

    private sealed class PreparedChange(Change change, string directory)
    {
        internal Change Change { get; } = change;
        internal string Directory { get; } = directory;
        internal string Next { get; } = Path.Combine(directory, "next");
        internal string Previous { get; } = Path.Combine(directory, "previous");
        internal bool Saved { get; set; }
        internal bool Installed { get; set; }
        internal bool Keep { get; set; }
    }
}
