using FluentAssertions;
using Forge.Application.DTOs;
using Forge.Application.Services;

namespace Forge.Application.Tests;

public class SpecDiffHunksTests
{
    private readonly SpecOperationApplier _applier = new();

    private const string SampleSpec = """
        # SPEC — Demo

        ## Objectif

        Initial.

        ## Règles métier

        - **RG1** — première règle
        - **RG2** — deuxième règle
        - **RG3** — troisième règle

        ## Critères d'acceptation

        - **CA1** — premier CA
        """;

    private static SpecOperationsDto Ops(params SpecOperationDto[] ops) => new(ops.ToList());

    [Fact]
    public void ComputeHunks_AddSection_ProducesAddHunk_WithoutBefore()
    {
        var hunks = _applier.ComputeHunks(SampleSpec, Ops(
            new SpecOperationDto("add_section", Name: "Hors-scope", Content: "- rien", Position: "end", Section: null, Id: null)));

        hunks.Should().HaveCount(1);
        var h = hunks[0];
        h.ChangeType.Should().Be("add");
        h.Label.Should().Be("Hors-scope");
        h.BeforeText.Should().BeNull();
        h.AfterText.Should().Be("- rien");
        h.Editable.Should().BeTrue();
        h.OpIndex.Should().Be(0);
    }

    [Fact]
    public void ComputeHunks_AppendToSection_ProducesAddHunk()
    {
        var hunks = _applier.ComputeHunks(SampleSpec, Ops(
            new SpecOperationDto("append_to_section", Name: "Règles métier", Content: "- **RG4** — ajoutée", Position: null, Section: null, Id: null)));

        var h = hunks[0];
        h.ChangeType.Should().Be("add");
        h.AfterText.Should().Be("- **RG4** — ajoutée");
        h.SectionName.Should().Be("Règles métier");
    }

    [Fact]
    public void ComputeHunks_ReplaceSection_ProducesModifyHunk_WithCurrentBody()
    {
        var hunks = _applier.ComputeHunks(SampleSpec, Ops(
            new SpecOperationDto("replace_section", Name: "Objectif", Content: "Nouveau but.", Position: null, Section: null, Id: null)));

        var h = hunks[0];
        h.ChangeType.Should().Be("modify");
        h.BeforeText.Should().Contain("Initial.");
        h.AfterText.Should().Be("Nouveau but.");
        h.Editable.Should().BeTrue();
    }

    [Fact]
    public void ComputeHunks_UpdateItem_ProducesModifyHunk_WithCurrentLine()
    {
        var hunks = _applier.ComputeHunks(SampleSpec, Ops(
            new SpecOperationDto("update_item", Section: "Règles métier", Id: "RG2", Content: "- **RG2** — reformulée", Name: null, Position: null)));

        var h = hunks[0];
        h.ChangeType.Should().Be("modify");
        h.Label.Should().Be("RG2 — Règles métier");
        h.BeforeText.Should().Be("- **RG2** — deuxième règle");
        h.AfterText.Should().Be("- **RG2** — reformulée");
    }

    [Fact]
    public void ComputeHunks_DeleteItem_ProducesDeleteHunk_NotEditable()
    {
        var hunks = _applier.ComputeHunks(SampleSpec, Ops(
            new SpecOperationDto("delete_item", Section: "Règles métier", Id: "RG3", Name: null, Content: null, Position: null)));

        var h = hunks[0];
        h.ChangeType.Should().Be("delete");
        h.BeforeText.Should().Be("- **RG3** — troisième règle");
        h.AfterText.Should().BeNull();
        h.Editable.Should().BeFalse();
    }

    [Fact]
    public void ComputeHunks_OnUnknownTarget_DegradesGracefully_WithoutThrowing()
    {
        var hunks = _applier.ComputeHunks(SampleSpec, Ops(
            new SpecOperationDto("update_item", Section: "Règles métier", Id: "RG99", Content: "x", Name: null, Position: null),
            new SpecOperationDto("replace_section", Name: "Inexistante", Content: "y", Position: null, Section: null, Id: null)));

        hunks.Should().HaveCount(2);
        hunks[0].BeforeText.Should().BeNull("item RG99 introuvable → dégradé");
        hunks[1].BeforeText.Should().BeNull("section Inexistante introuvable → dégradé");
    }

    [Fact]
    public void ComputeHunks_PreservesOperationOrderAndIndex()
    {
        var hunks = _applier.ComputeHunks(SampleSpec, Ops(
            new SpecOperationDto("delete_item", Section: "Règles métier", Id: "RG1", Name: null, Content: null, Position: null),
            new SpecOperationDto("add_section", Name: "Annexe", Content: "x", Position: "end", Section: null, Id: null)));

        hunks[0].OpIndex.Should().Be(0);
        hunks[0].ChangeType.Should().Be("delete");
        hunks[1].OpIndex.Should().Be(1);
        hunks[1].ChangeType.Should().Be("add");
    }
}
