using FluentAssertions;
using Forge.Infrastructure.Agents;

namespace Forge.Infrastructure.Tests.Agents;

public class FileAgentProfileProviderTests : IDisposable
{
    private readonly string _dir;

    public FileAgentProfileProviderTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "forge-agents-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private void WriteProfile(string fileName, string content) =>
        File.WriteAllText(Path.Combine(_dir, fileName), content);

    [Fact]
    public void GetByPhase_And_GetByKey_ReturnMatchingProfile()
    {
        WriteProfile("spec.md",
            "---\nkey: spec\ndisplayName: Analyste\nphase: spec\nmodel:\n---\nPrompt spec.\n");

        var provider = new FileAgentProfileProvider(_dir);

        provider.GetByPhase("spec").SystemPrompt.Should().Be("Prompt spec.");
        provider.GetByKey("spec").DisplayName.Should().Be("Analyste");
        provider.All().Should().HaveCount(1);
    }

    [Fact]
    public void GetByPhase_UnknownPhase_Throws()
    {
        WriteProfile("spec.md",
            "---\nkey: spec\ndisplayName: Analyste\nphase: spec\nmodel:\n---\nPrompt spec.\n");

        var provider = new FileAgentProfileProvider(_dir);

        var act = () => provider.GetByPhase("design");
        act.Should().Throw<KeyNotFoundException>();
    }

    [Fact]
    public void Constructor_MissingDirectory_Throws()
    {
        var act = () => new FileAgentProfileProvider(Path.Combine(_dir, "absent"));
        act.Should().Throw<DirectoryNotFoundException>();
    }

    [Fact]
    public void Constructor_EmptyDirectory_Throws()
    {
        var act = () => new FileAgentProfileProvider(_dir);
        act.Should().Throw<InvalidOperationException>();
    }
}
