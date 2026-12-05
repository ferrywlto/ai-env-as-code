using System.Buffers;

namespace Aec;

// Paths embedded in initialized blocks describe the machine that wrote the block.
// Only local command arguments should be resolved using the current OS.
internal static class RecordedRepositoryPath
{
    private static readonly SearchValues<char> InvalidWindowsSegmentCharacters =
        SearchValues.Create("<>:\"/|?*");

    internal static string Normalize(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (path.IndexOfAny(['`', '\r', '\n', '\0']) >= 0)
        {
            throw new ArgumentException("Repository path cannot be embedded in managed instructions.");
        }

        var posix = path.StartsWith('/');
        var nativeStyle = OperatingSystem.IsWindows() ? !posix : posix;
        if (nativeStyle && Path.IsPathFullyQualified(path))
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        }

        if (posix ? IsCanonicalPosixPath(path) : IsCanonicalWindowsPath(path))
        {
            return path;
        }

        throw new ArgumentException("Recorded repository must be an absolute, normalized path.");
    }

    internal static bool Equal(string left, string right)
    {
        var normalizedLeft = Normalize(left);
        var normalizedRight = Normalize(right);
        var comparison = Separator(normalizedLeft) == '\\'
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        return string.Equals(normalizedLeft, normalizedRight, comparison);
    }

    internal static char Separator(string path) => path.StartsWith('/') ? '/' : '\\';

    internal static string Combine(string repository, params string[] components)
    {
        var separator = Separator(repository);
        var suffix = string.Join(separator, components);
        return repository.EndsWith(separator) ? repository + suffix : repository + separator + suffix;
    }

    private static bool IsCanonicalPosixPath(string path) =>
        path == "/" || path[1..].Split('/').All(IsCanonicalSegment);

    private static bool IsCanonicalWindowsPath(string path)
    {
        // The prefix is part of the recorded spelling. Strip it only for validation.
        if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
        {
            return IsCanonicalUncPath(path[8..]);
        }
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal) ||
            path.StartsWith(@"\\.\", StringComparison.Ordinal))
        {
            return IsCanonicalWindowsDrivePath(path[4..]);
        }
        if (path.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return IsCanonicalUncPath(path[2..]);
        }

        return IsCanonicalWindowsDrivePath(path);
    }

    private static bool IsCanonicalWindowsDrivePath(string path) =>
        path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] == '\\' &&
        (path.Length == 3 || path[3..].Split('\\').All(IsCanonicalWindowsSegment));

    private static bool IsCanonicalUncPath(string path)
    {
        var segments = path.Split('\\');
        if (segments.Length == 3 && segments[^1].Length == 0)
        {
            // Windows can preserve the trailing separator of the share root.
            segments = segments[..^1];
        }
        return segments.Length >= 2 && segments.All(IsCanonicalWindowsSegment);
    }

    private static bool IsCanonicalSegment(string segment) =>
        segment.Length != 0 && segment is not "." and not "..";

    private static bool IsCanonicalWindowsSegment(string segment) =>
        IsCanonicalSegment(segment) && segment.AsSpan().IndexOfAny(InvalidWindowsSegmentCharacters) < 0 &&
        !segment.Any(static character => character < ' ');
}
