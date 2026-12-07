using System.Security.Cryptography;
using System.Text;

namespace Aec.Tests;

[Trait("Category", "Unit")]
public sealed class AecInstructionBlockTests
{
    private static readonly string Repository = Path.Combine(
        Path.GetTempPath(),
        "aec instruction block tests",
        "data repository");

    private static string CodexLatestLf => $"""
        <!-- AEC:BEGIN version=5 -->
        ## AI Environment as Code

        Use the `$aec` skill for changes to managed personal Codex instructions or configuration.

        The AEC data repository selected by `--repo` is `{Repository}`.
        Treat its Git commit history as the source of truth.
        The canonical Codex instructions are `{Path.Combine(Repository, "environment", "providers", "codex", "AGENTS.md")}`.
        Preserve instructions outside this managed block; do not edit the runtime `AGENTS.md` as the source of truth.

        For repository-to-runtime changes, edit and commit the canonical source, run `aec apply`, then verify with `aec status`.
        Use `aec backup` only for an explicitly authorized runtime-to-repository capture.
        If AEC is unavailable or validation fails, stop without changing managed runtime state.
        <!-- AEC:END -->
        """;

    private static string ChatGptLatestLf => $"""
        <!-- AEC:BEGIN version=6 -->
        ## AI Environment as Code

        Use the `$aec` skill for changes to managed personal Codex instructions or configuration.

        The AEC data repository selected by `--repo` is `{Repository}`.
        Treat its Git commit history as the source of truth.
        The canonical Codex instructions are `{Path.Combine(Repository, "environment", "providers", "codex", "AGENTS.md")}`.
        Preserve instructions outside this managed block; do not edit the runtime `AGENTS.md` as the source of truth.

        For repository-to-runtime changes, edit and commit the canonical source, run `aec apply`, then verify with `aec status`.
        Use `aec backup` only for an explicitly authorized runtime-to-repository capture.
        If AEC is unavailable or validation fails, stop without changing managed runtime state.

        Manual ChatGPT instruction backups live under `{Path.Combine(Repository, "environment", "providers", "chatgpt")}{Path.DirectorySeparatorChar}`.
        If you detect uncommitted changes there, say that a manual backup is pending and ask before running AEC validation, exact-path staging, commit, and push.
        Never automatically capture from or deploy to ChatGPT, and never claim account-side runtime verification.
        <!-- AEC:END -->
        """;

    [Fact]
    public void PrependsTheCurrentBlockAndOneBlankLine()
    {
        var original = Utf8("# Existing\n\nKeep this.\n");

        var merged = AecInstructionBlock.Merge(original, Repository);

        Assert.Equal(Utf8($"{CodexLatestLf}\n\n# Existing\n\nKeep this.\n"), merged);
    }

    [Fact]
    public void UsesTheExistingCrLfStyleForTheManagedBlock()
    {
        var original = Utf8("# Existing\r\nKeep this.\r\n");

        var merged = AecInstructionBlock.Merge(original, Repository);

        var expectedBlock = CodexLatestLf.ReplaceLineEndings("\r\n");
        Assert.Equal(Utf8($"{expectedBlock}\r\n\r\n# Existing\r\nKeep this.\r\n"), merged);
    }

    [Fact]
    public void PreservesUtf8BomAtByteZero()
    {
        var original = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Utf8("Existing\n")).ToArray();

        var merged = AecInstructionBlock.Merge(original, Repository);

        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, merged[..3]);
        Assert.Equal(Utf8($"{CodexLatestLf}\n\nExisting\n"), merged[3..]);
    }

    [Fact]
    public void ExactCurrentBlockIsPreservedByteForByte()
    {
        var original = Utf8(
            $"prefix\n{CodexLatestLf}\nsuffix\n");

        var merged = AecInstructionBlock.Merge(original, Repository);

        Assert.Equal(original, merged);
    }

    [Fact]
    public void CurrentVersionWithAnotherRepositoryIsReplaced()
    {
        var otherRepository = Path.Combine(Path.GetTempPath(), "other data repository");
        var original = Utf8(
            $"prefix\n{CodexLatestLf.Replace(Repository, otherRepository, StringComparison.Ordinal)}\nsuffix\n");

        var merged = AecInstructionBlock.Merge(original, Repository);

        Assert.Equal(Utf8($"prefix\n{CodexLatestLf}\nsuffix\n"), merged);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    public void OlderOrStaleBlockIsReplacedInPlaceWithoutChangingOtherBytes(int version)
    {
        var original = Utf8(
            $"prefix\r\n<!-- AEC:BEGIN version={version} -->\r\nold\r\n<!-- AEC:END -->\r\nsuffix\r\n");

        var merged = AecInstructionBlock.Merge(original, Repository);

        var expectedBlock = CodexLatestLf.ReplaceLineEndings("\r\n");
        Assert.Equal(Utf8($"prefix\r\n{expectedBlock}\r\nsuffix\r\n"), merged);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void ChatGptProviderUpgradesTheCodexBlockToVersionSix(int version)
    {
        var original = Utf8(
            $"prefix\n<!-- AEC:BEGIN version={version} -->\ncustom body\n<!-- AEC:END -->\nsuffix\n");

        var merged = AecInstructionBlock.MergeForChatGptProvider(original, Repository);

        Assert.Equal(Utf8($"prefix\n{ChatGptLatestLf}\nsuffix\n"), merged);
    }

    [Fact]
    public void ChatGptProviderPreservesItsExactCurrentBlockByteForByte()
    {
        var original = Utf8(
            $"prefix\n{ChatGptLatestLf}\nsuffix\n");

        var merged = AecInstructionBlock.MergeForChatGptProvider(original, Repository);

        Assert.Equal(original, merged);
    }

    [Fact]
    public void ChatGptProviderReconcilesItsCurrentVersionAfterRepositoryMove()
    {
        var oldRepository = Path.Combine(Path.GetTempPath(), "old data repository");
        var original = Utf8(
            $"prefix\n{ChatGptLatestLf.Replace(Repository, oldRepository, StringComparison.Ordinal)}\nsuffix\n");

        var merged = AecInstructionBlock.MergeForChatGptProvider(original, Repository);

        Assert.Equal(Utf8($"prefix\n{ChatGptLatestLf}\nsuffix\n"), merged);
    }

    [Theory]
    [InlineData(false, 9)]
    [InlineData(true, 10)]
    public void PortableBlockPointsToTheSelectedTargetAndPreservesItsVariant(
        bool includeChatGptGuidance,
        int expectedVersion)
    {
        const string platform = "macos-arm64";
        var original = Utf8("authored instructions\n");

        var managed = AecInstructionBlock.MergeForPortableTarget(
            original, Repository, platform, includeChatGptGuidance);
        var binding = AecInstructionBlock.ReadRepositoryBinding(managed);
        var text = Encoding.UTF8.GetString(managed);

        Assert.Equal(expectedVersion, binding?.Version);
        Assert.Equal(Repository, binding?.Repository);
        Assert.Equal(platform, binding?.Platform);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(original)),
            binding?.TargetDigest);
        Assert.Contains(Path.Combine(Repository, "environment", "targets", platform,
            "codex", "AGENTS.md"), text, StringComparison.Ordinal);
        Assert.Contains("Edit the authored shared, platform, or Codex overlay source", text,
            StringComparison.Ordinal);
        Assert.DoesNotContain(Path.Combine(Repository, "environment", "providers", "codex",
            "AGENTS.md"), text, StringComparison.Ordinal);
        Assert.Equal(includeChatGptGuidance,
            text.Contains("Manual ChatGPT instruction backups live under", StringComparison.Ordinal));
        Assert.Equal(managed, AecInstructionBlock.MergeForPortableTarget(
            managed, Repository, platform, includeChatGptGuidance));
        Assert.Equal(original, AecInstructionBlock.Remove(managed).Content);
        Assert.Throws<InvalidDataException>(() => AecInstructionBlock.Merge(managed, Repository));
    }

    [Theory]
    [InlineData(false, 9)]
    [InlineData(true, 10)]
    public void PortableBlockRebindingKeepsItsVersionAndPlatform(
        bool includeChatGptGuidance,
        int expectedVersion)
    {
        var previousRepository = Path.Combine(Path.GetTempPath(), "previous data repository");
        var managed = AecInstructionBlock.MergeForPortableTarget(
            Utf8("authored instructions\n"), previousRepository, "windows-x64",
            includeChatGptGuidance);

        var rebound = AecInstructionBlock.RebindRepository(managed, Repository);
        var binding = AecInstructionBlock.ReadRepositoryBinding(rebound);

        Assert.Equal(expectedVersion, binding?.Version);
        Assert.Equal("windows-x64", binding?.Platform);
        Assert.Equal(Repository, binding?.Repository);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(
            Utf8("authored instructions\n"))), binding?.TargetDigest);
        Assert.DoesNotContain(previousRepository, Encoding.UTF8.GetString(rebound),
            StringComparison.Ordinal);
    }

    [Fact]
    public void PortableBindingRejectsTamperedTargetAndUnsupportedPlatform()
    {
        var managed = AecInstructionBlock.MergeForPortableTarget(
            [], Repository, "linux-arm64", includeChatGptGuidance: false);
        var tampered = Encoding.UTF8.GetString(managed).Replace(
            Path.Combine("environment", "targets", "linux-arm64", "codex", "AGENTS.md"),
            Path.Combine("environment", "targets", "linux-arm64", "copilot", "AGENTS.md"),
            StringComparison.Ordinal);

        Assert.Throws<InvalidDataException>(() =>
            AecInstructionBlock.ReadRepositoryBinding(Utf8(tampered)));
        Assert.Throws<ArgumentException>(() => AecInstructionBlock.MergeForPortableTarget(
            [], Repository, "../another-platform", includeChatGptGuidance: false));
    }

    [Theory]
    [InlineData("not-a-sha256")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public void PortableBindingRejectsMalformedTargetDigest(string invalidDigest)
    {
        var managed = AecInstructionBlock.MergeForPortableTarget(
            Utf8("authored instructions\n"), Repository, "macos-arm64",
            includeChatGptGuidance: false);
        var digest = AecInstructionBlock.ReadRepositoryBinding(managed)!.TargetDigest!;
        var tampered = Encoding.UTF8.GetString(managed)
            .Replace(digest, invalidDigest, StringComparison.Ordinal);

        Assert.Throws<InvalidDataException>(() =>
            AecInstructionBlock.ReadRepositoryBinding(Utf8(tampered)));
    }

    [Theory]
    [InlineData(false, 9, 7)]
    [InlineData(true, 10, 8)]
    public void EarlierPortableBlockRemainsReadableWithoutADigest(
        bool includeChatGptGuidance,
        int stampedVersion,
        int earlierVersion)
    {
        var stamped = AecInstructionBlock.MergeForPortableTarget(
            Utf8("authored instructions\n"), Repository, "macos-arm64",
            includeChatGptGuidance);
        var digest = AecInstructionBlock.ReadRepositoryBinding(stamped)!.TargetDigest!;
        var earlier = Encoding.UTF8.GetString(stamped)
            .Replace($"version={stampedVersion}", $"version={earlierVersion}",
                StringComparison.Ordinal)
            .Replace($"The last-applied target SHA-256 is `{digest}`.\n", string.Empty,
                StringComparison.Ordinal);

        var binding = AecInstructionBlock.ReadRepositoryBinding(Utf8(earlier));

        Assert.Equal(earlierVersion, binding?.Version);
        Assert.Null(binding?.TargetDigest);
    }

    [Fact]
    public void RemovesAPrependedBlockAndRestoresOriginalBytes()
    {
        var original = new byte[] { 0xEF, 0xBB, 0xBF }
            .Concat(Utf8("outside\r\nkeep\r\n"))
            .ToArray();
        var managed = AecInstructionBlock.MergeForChatGptProvider(original, Repository);

        var removal = AecInstructionBlock.Remove(managed);

        Assert.True(removal.Removed);
        Assert.Equal(original, removal.Content);
    }

    [Fact]
    public void RemovesAnInPlaceBlockWithoutLeavingAnEmptyLine()
    {
        var managed = Utf8($"prefix\n{CodexLatestLf}\nsuffix\n");

        var removal = AecInstructionBlock.Remove(managed);

        Assert.True(removal.Removed);
        Assert.Equal(Utf8("prefix\nsuffix\n"), removal.Content);
    }

    [Fact]
    public void MissingBlockIsReturnedUnchanged()
    {
        var original = Utf8("outside\n");

        var removal = AecInstructionBlock.Remove(original);

        Assert.False(removal.Removed);
        Assert.Same(original, removal.Content);
    }

    [Theory]
    [InlineData(false, 5)]
    [InlineData(true, 6)]
    public void ReadsAndRebindsARecognizedRepositoryBlock(
        bool includeChatGptProvider,
        int expectedVersion)
    {
        var oldRepository = Path.Combine(Path.GetTempPath(), "old data repository");
        var original = includeChatGptProvider
            ? AecInstructionBlock.MergeForChatGptProvider(
                Utf8("prefix\r\nsuffix\r\n"),
                oldRepository)
            : AecInstructionBlock.Merge(Utf8("prefix\r\nsuffix\r\n"), oldRepository);

        var binding = AecInstructionBlock.ReadRepositoryBinding(original);
        var rebound = AecInstructionBlock.RebindRepository(original, Repository);
        var expected = includeChatGptProvider
            ? AecInstructionBlock.MergeForChatGptProvider(original, Repository)
            : AecInstructionBlock.Merge(original, Repository);

        Assert.NotNull(binding);
        Assert.Equal(expectedVersion, binding.Version);
        Assert.Equal(oldRepository, binding.Repository);
        Assert.Equal(expected, rebound);
        Assert.Equal(1, Encoding.UTF8.GetString(rebound).Split("<!-- AEC:BEGIN").Length - 1);
        Assert.EndsWith(
            "prefix\r\nsuffix\r\n",
            Encoding.UTF8.GetString(rebound),
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(3, 5)]
    [InlineData(4, 6)]
    public void ReadsAndRebindsHistoricalManagedBlock(int historicalVersion, int currentVersion)
    {
        var oldRepository = Path.Combine(Path.GetTempPath(), "historical data repository");
        var original = AecInstructionBlock.MergeForVersion(
            Utf8("prefix\nsuffix\n"),
            oldRepository,
            historicalVersion);

        var binding = AecInstructionBlock.ReadRepositoryBinding(original);
        var rebound = AecInstructionBlock.RebindRepository(original, Repository);

        Assert.NotNull(binding);
        Assert.Equal(historicalVersion, binding.Version);
        Assert.Equal(currentVersion, AecInstructionBlock.ReadRepositoryBinding(rebound)?.Version);
        Assert.EndsWith("prefix\nsuffix\n", Encoding.UTF8.GetString(rebound), StringComparison.Ordinal);
    }

    [Fact]
    public void OrdinaryMergeDoesNotRemoveHistoricalChatGptGuidance()
    {
        var providerBlock = AecInstructionBlock.MergeForVersion(
            Utf8("instructions\n"),
            Repository,
            4);

        Assert.Throws<InvalidDataException>(() =>
            AecInstructionBlock.Merge(providerBlock, Repository));
    }

    [Theory]
    [InlineData(@"/Users/ferry/aec-data", "/")]
    [InlineData(@"C:\Users\ferry\aec-data", @"\")]
    [InlineData(@"\\host\share\aec-data", @"\")]
    public void RecognizesAndReconstructsCanonicalBlocksFromEitherOs(string recorded, string separator)
    {
        var authored = Utf8("Original instructions.\n");
        var expectedBlock = ChatGptLatestLf
            .Replace(Path.Combine(Repository, "environment", "providers", "codex", "AGENTS.md"),
                recorded + separator + string.Join(separator, "environment", "providers", "codex", "AGENTS.md"),
                StringComparison.Ordinal)
            .Replace(Path.Combine(Repository, "environment", "providers", "chatgpt") + Path.DirectorySeparatorChar,
                recorded + separator + string.Join(separator, "environment", "providers", "chatgpt") + separator,
                StringComparison.Ordinal)
            .Replace(Repository, recorded, StringComparison.Ordinal);

        var canonical = Utf8(expectedBlock + "\n\nOriginal instructions.\n");

        Assert.Equal(recorded, AecInstructionBlock.ReadRepositoryBinding(canonical)?.Repository);
        Assert.Equal(canonical, AecInstructionBlock.MergeForVersion(authored, recorded, 6));
        Assert.False(AecInstructionBlock.RepositoryPathsEqual(recorded, Repository));
        var rebound = AecInstructionBlock.RebindRepository(canonical, Repository);
        Assert.Equal(Repository, AecInstructionBlock.ReadRepositoryBinding(rebound)?.Repository);
        Assert.True(rebound.AsSpan().EndsWith(authored));
    }

    [Theory]
    [InlineData("relative/path")]
    [InlineData(@"C:relative")]
    [InlineData(@"\rooted-without-drive")]
    public void RejectsRecordedPathsThatAreRelativeOnEitherOs(string relative)
    {
        var canonical = Utf8(ChatGptLatestLf.Replace(Repository, relative, StringComparison.Ordinal));

        Assert.Throws<InvalidDataException>(() => AecInstructionBlock.ReadRepositoryBinding(canonical));
    }

    [Theory]
    [InlineData("/Users/ferry/aec-data", "macos-arm64", "/")]
    [InlineData(@"C:\Users\ferry\aec-data", "windows-x64", @"\")]
    public void RecognizesStampedTargetsFromEitherOs(string recorded, string platform, string separator)
    {
        var authored = Utf8("Original instructions.\n");
        var native = AecInstructionBlock.MergeForPortableTarget(
            authored, Repository, platform, includeChatGptGuidance: false);
        var nativeTarget = Path.Combine(Repository, "environment", "targets", platform, "codex", "AGENTS.md");
        var recordedTarget = string.Join(separator, recorded, "environment", "targets", platform, "codex", "AGENTS.md");
        var canonical = Utf8(Encoding.UTF8.GetString(native)
            .Replace(nativeTarget, recordedTarget, StringComparison.Ordinal)
            .Replace(Repository, recorded, StringComparison.Ordinal));

        var binding = AecInstructionBlock.ReadRepositoryBinding(canonical);

        Assert.Equal(recorded, binding?.Repository);
        Assert.Equal(platform, binding?.Platform);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(authored)), binding?.TargetDigest);
    }

    [Fact]
    public void InstructionsWithoutAManagedBlockHaveNoRepositoryBinding()
    {
        Assert.Null(AecInstructionBlock.ReadRepositoryBinding(Utf8("ordinary instructions\n")));
    }

    [Fact]
    public void RepositoryBindingRejectsAnOlderManagedBlock()
    {
        var content = Utf8(
            "<!-- AEC:BEGIN version=2 -->\nold\n<!-- AEC:END -->\n");

        var exception = Assert.Throws<InvalidDataException>(() =>
            AecInstructionBlock.ReadRepositoryBinding(content));

        Assert.Contains("supported initialized AEC block", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("relative-path")]
    [InlineData("unexpected managed text")]
    public void RepositoryBindingRequiresTheExactSupportedTemplate(string replacement)
    {
        var valid = Encoding.UTF8.GetString(AecInstructionBlock.Merge([], Repository));
        var changed = replacement == "relative-path"
            ? valid.Replace(Repository, replacement, StringComparison.Ordinal)
            : valid.Replace(
                "Treat its Git commit history as the source of truth.",
                replacement,
                StringComparison.Ordinal);

        Assert.Throws<InvalidDataException>(() =>
            AecInstructionBlock.ReadRepositoryBinding(Utf8(changed)));
    }

    [Fact]
    public void RepositoryPathComparisonIgnoresAnEquivalentTrailingSeparator()
    {
        Assert.True(AecInstructionBlock.RepositoryPathsEqual(
            Repository,
            Repository + Path.DirectorySeparatorChar));
    }

    [Fact]
    public void RepositoryPathComparisonKeepsCaseDistinctOnUnix()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        Assert.False(AecInstructionBlock.RepositoryPathsEqual(
            Path.Combine(Repository, "CaseSensitive"),
            Path.Combine(Repository, "casesensitive")));
    }

    [Theory]
    [InlineData("`")]
    [InlineData("\n")]
    [InlineData("\r")]
    public void RejectsRepositoryPathsThatCannotBeSafelyEmbedded(string unsafeCharacter)
    {
        var repository = Repository + unsafeCharacter + "suffix";

        var exception = Assert.Throws<ArgumentException>(() =>
            AecInstructionBlock.Merge([], repository));

        Assert.Contains("cannot be embedded", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<!-- AEC:BEGIN version=1 -->\nmissing end\n")]
    [InlineData("<!-- AEC:END -->\nmissing begin\n")]
    [InlineData(" <!-- AEC:BEGIN version=1 -->\nbody\n<!-- AEC:END -->\n")]
    [InlineData("<!-- AEC:BEGIN version=1 --> extra\nbody\n<!-- AEC:END -->\n")]
    [InlineData("<!-- AEC:BEGIN version=1 -->\nbody\n<!-- AEC:END --> extra\n")]
    [InlineData("<!-- AEC:END -->\n<!-- AEC:BEGIN version=1 -->\n")]
    [InlineData("<!-- AEC:BEGIN version=1 -->\n<!-- AEC:BEGIN version=1 -->\n<!-- AEC:END -->\n")]
    public void RejectsMalformedOrAmbiguousMarkers(string content)
    {
        Assert.Throws<InvalidDataException>(() =>
            AecInstructionBlock.Merge(Utf8(content), Repository));
    }

    [Theory]
    [InlineData("")]
    [InlineData("01")]
    [InlineData("-1")]
    [InlineData(" 1")]
    public void RejectsInvalidVersions(string version)
    {
        var content = Utf8(
            $"<!-- AEC:BEGIN version={version} -->\nbody\n<!-- AEC:END -->\n");

        Assert.Throws<InvalidDataException>(() =>
            AecInstructionBlock.Merge(content, Repository));
    }

    [Fact]
    public void RejectsNewerVersions()
    {
        var content = Utf8(
            "<!-- AEC:BEGIN version=999999999999999999999 -->\nfuture\n<!-- AEC:END -->\n");

        var exception = Assert.Throws<InvalidDataException>(() =>
            AecInstructionBlock.Merge(content, Repository));

        Assert.Contains("newer unsupported", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(InvalidText))]
    public void RejectsInvalidInstructionText(byte[] content)
    {
        Assert.Throws<InvalidDataException>(() =>
            AecInstructionBlock.Merge(content, Repository));
    }

    [Fact]
    public void RejectsMergedContentOverOneMiB()
    {
        var content = Enumerable.Repeat((byte)'a', AecApplication.MaximumTextBytes).ToArray();

        var exception = Assert.Throws<InvalidDataException>(() =>
            AecInstructionBlock.Merge(content, Repository));

        Assert.Contains("exceed 1 MiB", exception.Message, StringComparison.Ordinal);
    }

    public static TheoryData<byte[]> InvalidText => new()
    {
        new byte[] { 0xC3, 0x28 },
        new byte[] { (byte)'a', 0, (byte)'b' }
    };

    private static byte[] Utf8(string value) => Encoding.UTF8.GetBytes(value);
}
