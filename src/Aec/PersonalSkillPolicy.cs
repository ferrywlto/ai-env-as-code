using System.Text;

namespace Aec;

internal static class PersonalSkillPolicy
{
    private const string SkillFileName = "SKILL.md";
    private const string InvocationPath = "invocation.txt";
    private const string CodexPolicyPath = "agents/openai.yaml";
    private const string UserInvocable = "user-invocable";
    private const string DisableModelInvocation = "disable-model-invocation";
    private const char Utf8ByteOrderMark = '\uFEFF';
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    internal static string GetName(byte[] skillFile) => ReadSkill(skillFile).Name;

    internal static IReadOnlyDictionary<string, byte[]> Capture(
        IReadOnlyDictionary<string, byte[]> files, bool codex)
    {
        CheckPolicyPathCasing(files.Keys);
        var canonical = new Dictionary<string, byte[]>(files, StringComparer.Ordinal);
        if (canonical.ContainsKey(InvocationPath))
        {
            throw new InvalidDataException(
                $"A runtime skill contains {InvocationPath}, which AEC reserves for canonical invocation policy.");
        }

        var skill = ReadSkill(RequireSkill(files));
        if (skill.UserInvocable == false)
        {
            throw new InvalidDataException(
                $"AEC cannot preserve {UserInvocable}: false in both Codex and Copilot. Review this skill before backing it up.");
        }

        bool? codexManual = canonical.Remove(CodexPolicyPath, out var codexPolicy)
            ? ReadCodexManual(codexPolicy)
            : null;
        var manual = codex ? codexManual == true : skill.DisableModelInvocation == true;
        var otherPolicy = codex ? skill.DisableModelInvocation : codexManual;
        if (otherPolicy.HasValue && otherPolicy.Value != manual)
        {
            throw new InvalidDataException(
                "The skill has conflicting Codex and Copilot invocation settings. Review both settings before backing it up.");
        }

        if (skill.InvocationLines.Count != 0)
        {
            canonical[SkillFileName] = StrictUtf8.GetBytes(string.Join('\n',
                skill.Lines.Where((_, index) => !skill.InvocationLines.Contains(index))));
        }

        if (manual)
        {
            canonical.Add(InvocationPath, "manual\n"u8.ToArray());
        }

        return canonical;
    }

    internal static IReadOnlyDictionary<string, byte[]> Render(
        IReadOnlyDictionary<string, byte[]> files, bool codex)
    {
        CheckPolicyPathCasing(files.Keys);
        var runtime = new Dictionary<string, byte[]>(files, StringComparer.Ordinal);
        var skill = ReadSkill(RequireSkill(files));
        if (skill.InvocationLines.Count != 0 || runtime.ContainsKey(CodexPolicyPath))
        {
            throw new InvalidDataException(
                $"A canonical skill must record invocation policy in {InvocationPath}. Back up the native skill to convert its policy.");
        }

        if (!runtime.Remove(InvocationPath, out var policy))
        {
            return runtime;
        }

        if (Decode(policy, InvocationPath).Trim() != "manual")
        {
            throw new InvalidDataException($"Canonical {InvocationPath} must contain 'manual' or be omitted.");
        }

        if (codex)
        {
            runtime.Add(CodexPolicyPath, "policy:\n  allow_implicit_invocation: false\n"u8.ToArray());
        }
        else
        {
            var lineEnding = skill.Lines[0].EndsWith('\r') ? "\r" : string.Empty;
            var lines = skill.Lines.ToList();
            lines.InsertRange(skill.HeaderEnd,
                [$"{UserInvocable}: true{lineEnding}", $"{DisableModelInvocation}: true{lineEnding}"]);
            runtime[SkillFileName] = StrictUtf8.GetBytes(string.Join('\n', lines));
        }

        return runtime;
    }

    private static void CheckPolicyPathCasing(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            if ((path != InvocationPath && path.Equals(InvocationPath, StringComparison.OrdinalIgnoreCase)) ||
                (path != CodexPolicyPath && path.Equals(CodexPolicyPath, StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidDataException(
                    $"Invocation policy path '{path}' must use the exact casing of {InvocationPath} or {CodexPolicyPath}.");
            }
        }
    }

    private static byte[] RequireSkill(IReadOnlyDictionary<string, byte[]> files) =>
        files.TryGetValue(SkillFileName, out var content)
            ? content
            : throw new InvalidDataException($"A skill requires {SkillFileName}.");

    private static SkillDocument ReadSkill(byte[] content)
    {
        // Split on LF only so each line retains any CR, including in the body.
        var lines = Decode(content, SkillFileName).Split('\n');
        if (lines[0].TrimStart(Utf8ByteOrderMark).TrimEnd('\r') != "---")
        {
            throw new InvalidDataException($"{SkillFileName} must begin with YAML front matter.");
        }

        var headerEnd = Array.FindIndex(lines, 1, line => line.TrimEnd('\r') == "---");
        if (headerEnd < 0)
        {
            throw new InvalidDataException($"{SkillFileName} is missing the closing YAML front matter delimiter.");
        }

        string? name = null;
        bool? userInvocable = null;
        bool? disableModelInvocation = null;
        var invocationLines = new List<int>();
        var previousWasScalar = false;
        for (var index = 1; index < headerEnd; index++)
        {
            var line = lines[index].TrimEnd('\r');
            if (string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith('#'))
            {
                continue;
            }

            // Indented metadata belongs to a top-level field. The fields
            // AEC interprets require a single-line scalar.
            if (char.IsWhiteSpace(line[0]))
            {
                if (previousWasScalar)
                {
                    throw new InvalidDataException($"{SkillFileName} name and invocation settings must be single-line scalars.");
                }

                continue;
            }

            var (key, value) = ReadEntry(line, SkillFileName);
            previousWasScalar = key is "name" or UserInvocable or DisableModelInvocation;
            switch (key)
            {
                case "name":
                    if (name is not null)
                    {
                        throw new InvalidDataException($"{SkillFileName} has more than one name.");
                    }

                    name = Unquote(value);
                    if (!IsSimpleKey(name))
                    {
                        throw new InvalidDataException($"{SkillFileName} name must be a simple scalar.");
                    }

                    break;
                case UserInvocable:
                    userInvocable = ReadInvocationBoolean(userInvocable, value, key);
                    invocationLines.Add(index);
                    break;
                case DisableModelInvocation:
                    disableModelInvocation = ReadInvocationBoolean(disableModelInvocation, value, key);
                    invocationLines.Add(index);
                    break;
            }
        }

        return new SkillDocument(lines, headerEnd,
            name ?? throw new InvalidDataException($"{SkillFileName} front matter must include a name."),
            userInvocable, disableModelInvocation, invocationLines);
    }

    private static bool ReadInvocationBoolean(bool? previous, string value, string key)
    {
        if (previous.HasValue)
        {
            throw new InvalidDataException($"{SkillFileName} repeats the {key} setting.");
        }

        return ReadBoolean(value, $"{SkillFileName} {key}");
    }

    private static bool ReadCodexManual(byte[] content)
    {
        var lines = Decode(content, CodexPolicyPath).TrimStart(Utf8ByteOrderMark).Split('\n')
            .Select(line => line.TrimEnd('\r'))
            .Where(line => !string.IsNullOrWhiteSpace(line) && !line.TrimStart().StartsWith('#'))
            .ToArray();
        if (lines.Length != 2 || lines[0][0] is ' ' or '\t' || lines[1][0] != ' ' ||
            ReadEntry(lines[0], CodexPolicyPath) != ("policy", ""))
        {
            throw UnsupportedCodexPolicy();
        }

        var (key, value) = ReadEntry(lines[1].TrimStart(' '), CodexPolicyPath);
        if (key != "allow_implicit_invocation")
        {
            throw UnsupportedCodexPolicy();
        }

        return !ReadBoolean(value, $"{CodexPolicyPath} {key}");
    }

    private static InvalidDataException UnsupportedCodexPolicy() => new(
        $"AEC only converts a policy-only {CodexPolicyPath} with allow_implicit_invocation. Review other Codex metadata before backing up this skill.");

    private static (string Key, string Value) ReadEntry(string line, string path)
    {
        var colon = line.IndexOf(':');
        if (colon <= 0 || (colon + 1 < line.Length && line[colon + 1] is not (' ' or '\t')))
        {
            throw UnsupportedMapping(path);
        }

        // Reject merge keys, aliases used as keys and other YAML structures that
        // could introduce invocation settings outside the literal fields we read.
        var key = Unquote(line[..colon].TrimEnd());
        if (!IsSimpleKey(key))
        {
            throw UnsupportedMapping(path);
        }

        var value = line[(colon + 1)..];
        for (var index = 1; index < value.Length; index++)
        {
            if (value[index] == '#' && char.IsWhiteSpace(value[index - 1]))
            {
                return (key, value[..index].Trim());
            }
        }

        return (key, value.Trim());
    }

    private static InvalidDataException UnsupportedMapping(string path) => new(
        $"{path} must use simple YAML mapping keys so AEC can determine its invocation settings.");

    private static string Unquote(string value) =>
        value.Length >= 2 && value[0] is '\'' or '"' && value[^1] == value[0]
            ? value[1..^1]
            : value;

    private static bool IsSimpleKey(string value) =>
        value.Length > 0 && value.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');

    private static bool ReadBoolean(string value, string label) => value switch
    {
        "true" => true,
        "false" => false,
        _ => throw new InvalidDataException($"{label} must be a literal true or false.")
    };

    private static string Decode(byte[] content, string path)
    {
        try
        {
            return StrictUtf8.GetString(content);
        }
        catch (DecoderFallbackException exception)
        {
            throw new InvalidDataException($"{path} must be valid UTF-8.", exception);
        }
    }

    private sealed record SkillDocument(string[] Lines, int HeaderEnd, string Name,
        bool? UserInvocable, bool? DisableModelInvocation, IReadOnlyList<int> InvocationLines);
}
