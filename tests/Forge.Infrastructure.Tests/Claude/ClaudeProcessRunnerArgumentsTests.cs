using FluentAssertions;
using Forge.Infrastructure.Claude;

namespace Forge.Infrastructure.Tests.Claude;

public class ClaudeProcessRunnerArgumentsTests
{
    [Fact]
    public void BuildClaudeArguments_AlwaysIncludesPrintAndTextFormat()
    {
        var args = ClaudeProcessRunner.BuildClaudeArguments("SYS", null);
        args.Should().ContainInOrder("--print", "--output-format", "text");
    }

    [Fact]
    public void BuildClaudeArguments_IncludesSystemPrompt()
    {
        var args = ClaudeProcessRunner.BuildClaudeArguments("MON PROMPT", null);
        args.Should().ContainInOrder("--append-system-prompt", "MON PROMPT");
    }

    [Fact]
    public void BuildClaudeArguments_WithModel_IncludesModelFlag()
    {
        var args = ClaudeProcessRunner.BuildClaudeArguments("SYS", "claude-opus-4-8");
        args.Should().ContainInOrder("--model", "claude-opus-4-8");
    }

    [Fact]
    public void BuildClaudeArguments_WithoutModel_OmitsModelFlag()
    {
        var args = ClaudeProcessRunner.BuildClaudeArguments("SYS", null);
        args.Should().NotContain("--model");
    }

    [Fact]
    public void BuildClaudeArguments_WithEmptySystemPrompt_OmitsSystemPromptFlag()
    {
        var args = ClaudeProcessRunner.BuildClaudeArguments("", null);
        args.Should().NotContain("--append-system-prompt");
    }
}
