using FluentAssertions;
using Forge.Infrastructure.Agents;

namespace Forge.Infrastructure.Tests.Agents;

public class AgentProfileParserTests
{
    private const string ValidProfile =
        "---\n" +
        "key: spec\n" +
        "displayName: Analyste produit\n" +
        "phase: spec\n" +
        "model: claude-opus-4-8\n" +
        "---\n" +
        "Tu es l'assistant produit du studio Forge.\n";

    [Fact]
    public void Parse_ValidProfile_ReturnsAllFields()
    {
        var profile = AgentProfileParser.Parse(ValidProfile);

        profile.Key.Should().Be("spec");
        profile.DisplayName.Should().Be("Analyste produit");
        profile.Phase.Should().Be("spec");
        profile.Model.Should().Be("claude-opus-4-8");
        profile.SystemPrompt.Should().Be("Tu es l'assistant produit du studio Forge.");
    }

    [Fact]
    public void Parse_EmptyModel_YieldsNullModel()
    {
        var content = "---\nkey: spec\ndisplayName: Analyste\nphase: spec\nmodel:\n---\nCorps du prompt.\n";

        var profile = AgentProfileParser.Parse(content);

        profile.Model.Should().BeNull();
        profile.SystemPrompt.Should().Be("Corps du prompt.");
    }

    [Fact]
    public void Parse_NoFrontmatter_Throws()
    {
        var act = () => AgentProfileParser.Parse("Pas de frontmatter ici.");
        act.Should().Throw<FormatException>().WithMessage("*frontmatter*");
    }

    [Fact]
    public void Parse_MissingRequiredKey_Throws()
    {
        var content = "---\ndisplayName: X\nphase: spec\n---\nCorps.\n";
        var act = () => AgentProfileParser.Parse(content);
        act.Should().Throw<FormatException>().WithMessage("*key*");
    }

    [Fact]
    public void Parse_EmptyBody_Throws()
    {
        var content = "---\nkey: spec\ndisplayName: X\nphase: spec\n---\n";
        var act = () => AgentProfileParser.Parse(content);
        act.Should().Throw<FormatException>().WithMessage("*corps*");
    }

    [Fact]
    public void Parse_CrlfLineEndings_YieldsSameResultAsLf()
    {
        var crlf = ValidProfile.Replace("\n", "\r\n");

        var profile = AgentProfileParser.Parse(crlf);

        profile.Key.Should().Be("spec");
        profile.SystemPrompt.Should().Be("Tu es l'assistant produit du studio Forge.");
    }
}
