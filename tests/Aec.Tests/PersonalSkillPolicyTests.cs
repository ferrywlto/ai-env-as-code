using System.Text;

namespace Aec.Tests;

[Trait("Category", "Unit")]
public sealed class PersonalSkillPolicyTests
{
    private const string PortableSkill = "---\r\nname: greeting\r\ndescription: Echo a message.\r\n---\r\nEcho the message verbatim.\r\n";

    [Fact]
    public void ManualCopilotSkillRoundTripsThroughBothNativeFormats()
    {
        const string utf8ByteOrderMark = "\uFEFF";
        const string copilotSkill = """
            ---
            name: greeting
            description: Echo a message.
            user-invocable: true
            disable-model-invocation: true
            ---
            Echo the message verbatim.
            """;
        var runtime = new Dictionary<string, byte[]>
        {
            ["SKILL.md"] = Encoding.UTF8.GetBytes(utf8ByteOrderMark + copilotSkill.ReplaceLineEndings("\r\n") + "\r\n"),
            ["assets/prompt.png"] = [0, 255, 13, 10]
        };

        var canonical = PersonalSkillPolicy.Capture(runtime, codex: false);
        Assert.Equal(utf8ByteOrderMark + PortableSkill, Encoding.UTF8.GetString(canonical["SKILL.md"]));
        Assert.Equal("manual\n"u8.ToArray(), canonical["invocation.txt"]);
        Assert.Equal(runtime["assets/prompt.png"], canonical["assets/prompt.png"]);

        var copilot = PersonalSkillPolicy.Render(canonical, codex: false);
        Assert.Equal(runtime["SKILL.md"], copilot["SKILL.md"]);
        Assert.Equal(runtime["assets/prompt.png"], copilot["assets/prompt.png"]);
        Assert.False(copilot.ContainsKey("invocation.txt"));

        var codex = PersonalSkillPolicy.Render(canonical, codex: true);
        Assert.Equal(canonical["SKILL.md"], codex["SKILL.md"]);
        Assert.Equal("policy:\n  allow_implicit_invocation: false\n"u8.ToArray(), codex["agents/openai.yaml"]);
        Assert.False(codex.ContainsKey("invocation.txt"));
        Assert.Equal(canonical["invocation.txt"], PersonalSkillPolicy.Capture(codex, codex: true)["invocation.txt"]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DefaultPolicyDoesNotAddMetadata(bool codex)
    {
        var files = new Dictionary<string, byte[]> { ["SKILL.md"] = Encoding.UTF8.GetBytes(PortableSkill) };

        var canonical = PersonalSkillPolicy.Capture(files, codex);
        var rendered = PersonalSkillPolicy.Render(canonical, codex);

        Assert.Equal("greeting", PersonalSkillPolicy.GetName(Assert.Single(rendered).Value));
        Assert.Equal(files["SKILL.md"], rendered["SKILL.md"]);
    }

    [Theory]
    [InlineData("user-invocable: false", "cannot preserve")]
    [InlineData("disable-model-invocation: &policy true", "literal true or false")]
    [InlineData("disable-model-invocation: true\ndisable-model-invocation: false", "repeats")]
    public void CaptureRejectsUnsupportedCopilotPolicy(string policy, string diagnostic)
    {
        var files = new Dictionary<string, byte[]>
        {
            ["SKILL.md"] = Encoding.UTF8.GetBytes($"---\nname: greeting\ndescription: Echo.\n{policy}\n---\nEcho.")
        };

        var error = Assert.Throws<InvalidDataException>(() => PersonalSkillPolicy.Capture(files, codex: false));

        Assert.Contains(diagnostic, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void CaptureRejectsUnsupportedCodexMetadata()
    {
        var files = new Dictionary<string, byte[]>
        {
            ["SKILL.md"] = Encoding.UTF8.GetBytes(PortableSkill),
            ["agents/openai.yaml"] = "interface:\n  display_name: Greeting\n"u8.ToArray()
        };

        var error = Assert.Throws<InvalidDataException>(() => PersonalSkillPolicy.Capture(files, codex: true));

        Assert.Contains("Review other Codex metadata", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Agents/openai.yaml")]
    [InlineData("agents/OpenAI.yaml")]
    [InlineData("Invocation.txt")]
    public void CaptureAndRenderRejectAliasesOfReservedMetadataPaths(string alias)
    {
        var files = new Dictionary<string, byte[]>
        {
            ["SKILL.md"] = Encoding.UTF8.GetBytes(PortableSkill),
            [alias] = []
        };

        var capture = Assert.Throws<InvalidDataException>(() => PersonalSkillPolicy.Capture(files, codex: true));
        var render = Assert.Throws<InvalidDataException>(() => PersonalSkillPolicy.Render(files, codex: true));

        Assert.Contains("exact casing", capture.Message, StringComparison.Ordinal);
        Assert.Equal(capture.Message, render.Message);
    }
}
