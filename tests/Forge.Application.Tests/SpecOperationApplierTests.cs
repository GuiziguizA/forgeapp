using FluentAssertions;
using Forge.Application.DTOs;
using Forge.Application.Exceptions;
using Forge.Application.Services;

namespace Forge.Application.Tests;

public class SpecOperationApplierTests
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
    public void Apply_AddSection_AtEnd_AppendsCorrectly()
    {
        var result = _applier.Apply(SampleSpec, Ops(
            new SpecOperationDto("add_section", Name: "Hors-scope", Content: "- rien pour l'instant", Position: "end", Section: null, Id: null)));

        result.Should().Contain("## Hors-scope");
        result.Should().Contain("- rien pour l'instant");
        result.IndexOf("## Hors-scope").Should().BeGreaterThan(result.IndexOf("## Critères d'acceptation"));
    }

    [Fact]
    public void Apply_AddSection_AfterNamedSection_InsertsAtCorrectPosition()
    {
        var result = _applier.Apply(SampleSpec, Ops(
            new SpecOperationDto("add_section", Name: "Hypothèses", Content: "- H1 — test", Position: "after:Objectif", Section: null, Id: null)));

        var idxObj = result.IndexOf("## Objectif");
        var idxHyp = result.IndexOf("## Hypothèses");
        var idxRg = result.IndexOf("## Règles métier");

        idxObj.Should().BeLessThan(idxHyp);
        idxHyp.Should().BeLessThan(idxRg);
    }

    [Fact]
    public void Apply_ReplaceSection_ReplacesEntireBlock_WithoutTouchingNextSection()
    {
        var result = _applier.Apply(SampleSpec, Ops(
            new SpecOperationDto("replace_section", Name: "Objectif", Content: "Nouveau but plus précis.", Position: null, Section: null, Id: null)));

        result.Should().Contain("Nouveau but plus précis.");
        result.Should().NotContain("Initial.");
        // Les sections suivantes doivent être préservées
        result.Should().Contain("## Règles métier");
        result.Should().Contain("RG1");
    }

    [Fact]
    public void Apply_AppendToSection_AddsContentBeforeNextSection()
    {
        var result = _applier.Apply(SampleSpec, Ops(
            new SpecOperationDto("append_to_section", Name: "Règles métier", Content: "- **RG4** — règle ajoutée", Position: null, Section: null, Id: null)));

        result.Should().Contain("- **RG4** — règle ajoutée");
        var idxRg4 = result.IndexOf("RG4");
        var idxCa = result.IndexOf("## Critères d'acceptation");
        idxRg4.Should().BeLessThan(idxCa, "RG4 doit rester dans la section Règles métier, avant la suivante");
    }

    [Fact]
    public void Apply_UpdateItem_ReplacesSingleItem_WithoutTouchingSiblings()
    {
        var result = _applier.Apply(SampleSpec, Ops(
            new SpecOperationDto("update_item", Section: "Règles métier", Id: "RG2", Content: "- **RG2** — règle reformulée", Name: null, Position: null)));

        result.Should().Contain("- **RG2** — règle reformulée");
        result.Should().NotContain("- **RG2** — deuxième règle");
        result.Should().Contain("- **RG1** — première règle");
        result.Should().Contain("- **RG3** — troisième règle");
    }

    [Fact]
    public void Apply_DeleteItem_RemovesSingleItem()
    {
        var result = _applier.Apply(SampleSpec, Ops(
            new SpecOperationDto("delete_item", Section: "Règles métier", Id: "RG2", Name: null, Content: null, Position: null)));

        result.Should().NotContain("- **RG2**");
        result.Should().Contain("- **RG1**");
        result.Should().Contain("- **RG3**");
    }

    [Fact]
    public void Apply_OnUnknownSection_ThrowsSpecOperationException()
    {
        var act = () => _applier.Apply(SampleSpec, Ops(
            new SpecOperationDto("replace_section", Name: "Inexistante", Content: "x", Position: null, Section: null, Id: null)));

        act.Should().Throw<SpecOperationException>().WithMessage("*Inexistante*");
    }

    // DEC-20260608-1230 : append_to_section permissif (mkdir -p semantics)
    [Fact]
    public void Apply_AppendToSection_OnUnknownSection_CreatesSectionInstead()
    {
        var result = _applier.Apply(SampleSpec, Ops(
            new SpecOperationDto("append_to_section", Name: "Hors-scope", Content: "- rien pour l'instant", Position: null, Section: null, Id: null)));

        result.Should().Contain("## Hors-scope");
        result.Should().Contain("- rien pour l'instant");
    }

    // DEC-20260608-1230 : depuis une spec vide, append_to_section doit créer les sections de manière idempotente
    [Fact]
    public void Apply_AppendToSection_OnEmptySpec_CreatesAllRequestedSections()
    {
        var result = _applier.Apply(string.Empty, Ops(
            new SpecOperationDto("append_to_section", Name: "Objectif", Content: "Le but est…", Position: null, Section: null, Id: null),
            new SpecOperationDto("append_to_section", Name: "Règles métier", Content: "- **RG1** — première", Position: null, Section: null, Id: null)));

        result.Should().Contain("## Objectif");
        result.Should().Contain("Le but est…");
        result.Should().Contain("## Règles métier");
        result.Should().Contain("RG1");
        result.IndexOf("## Objectif").Should().BeLessThan(result.IndexOf("## Règles métier"));
    }

    [Fact]
    public void Apply_OnUnknownItemId_ThrowsSpecOperationException()
    {
        var act = () => _applier.Apply(SampleSpec, Ops(
            new SpecOperationDto("update_item", Section: "Règles métier", Id: "RG99", Content: "x", Name: null, Position: null)));

        act.Should().Throw<SpecOperationException>().WithMessage("*RG99*");
    }

    [Fact]
    public void Apply_OnUnknownOp_ThrowsSpecOperationException()
    {
        var act = () => _applier.Apply(SampleSpec, Ops(
            new SpecOperationDto("nuke_everything", Name: null, Content: null, Position: null, Section: null, Id: null)));

        act.Should().Throw<SpecOperationException>().WithMessage("*nuke_everything*");
    }
}
