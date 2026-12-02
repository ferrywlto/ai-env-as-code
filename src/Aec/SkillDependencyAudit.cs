using System.Text.RegularExpressions;

namespace Aec;

internal static partial class SkillDependencyAudit
{
    internal static bool Run(string harness, string? root, IEnumerable<string> enrolled, TextWriter output)
    {
        if (root is null)
        {
            return false;
        }

        output.WriteLine($"{harness} ({root}):");
        var complete = true;
        var dependencies = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var name in enrolled.Order(StringComparer.Ordinal))
        {
            var directory = Path.Combine(root, name);
            var manifest = Path.Combine(directory, "SKILL.md");
            AecApplication.EnsureNoLinksInExistingPath(directory, "Installed skill directory");
            var file = new FileInfo(manifest);
            if (file.LinkTarget is not null || (file.Exists && (file.Attributes & FileAttributes.ReparsePoint) != 0))
            {
                throw new InvalidDataException($"Expected a regular installed skill manifest: {manifest}");
            }
            if (!file.Exists)
            {
                output.WriteLine($"  missing installation: {name}");
                complete = false;
                continue;
            }

            foreach (var path in ExternalPaths(directory, File.ReadAllText(manifest)).Distinct(StringComparer.Ordinal))
            {
                if (!dependencies.TryGetValue(path, out var skills))
                {
                    skills = [];
                    dependencies.Add(path, skills);
                }
                skills.Add(name);
            }
        }

        foreach (var (path, skills) in dependencies)
        {
            var target = new FileInfo(path);
            var present = target.LinkTarget is null ? target.Exists : File.Exists(target.ResolveLinkTarget(true)?.FullName);
            output.WriteLine($"  {(present ? "present" : "missing")}: {path} ({string.Join(", ", skills)})");
            complete &= present;
        }
        if (dependencies.Count == 0 && complete)
        {
            output.WriteLine("  No external file dependencies found.");
        }
        return complete;
    }

    private static IEnumerable<string> ExternalPaths(string directory, string manifest)
    {
        foreach (Match match in InlineLink().Matches(manifest))
        {
            var destination = match.Groups["path"].Value.Split(['#', '?'], 2)[0];
            var relative = Uri.UnescapeDataString(destination);
            if (relative.Length == 0 || relative.StartsWith("~/", StringComparison.Ordinal) ||
                relative.Any(char.IsControl) || relative.Contains(':') || relative.Contains('\\') ||
                Path.IsPathRooted(relative))
            {
                continue;
            }

            var path = Path.GetFullPath(relative, directory);
            var fromSkill = Path.GetRelativePath(directory, path);
            if (fromSkill == ".." || fromSkill.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                yield return path;
            }
        }
    }

    [GeneratedRegex("""\[[^\]\r\n]*\]\((?:<(?<path>[^>\r\n]+)>|(?<path>[^\s()<>]+))\)""",
        RegexOptions.NonBacktracking)]
    private static partial Regex InlineLink();
}
