namespace Forge.Application.DTOs;

/// <summary>
/// Représente un changement unitaire (un hunk) d'une proposition, prêt à être rendu
/// façon merge-request dans le panneau Spécification (vert/rouge/jaune).
/// </summary>
/// <param name="OpIndex">Index de l'opération dans le tableau JSON-ops d'origine.</param>
/// <param name="Op">Type d'opération brut (add_section, replace_section, …).</param>
/// <param name="ChangeType">Catégorie d'affichage : "add" | "delete" | "modify".</param>
/// <param name="Label">Libellé lisible : nom de section ou "{id} — {section}".</param>
/// <param name="SectionName">Nom de la section ciblée (ancre pour le rendu dans le flux).</param>
/// <param name="BeforeText">Texte courant remplacé/supprimé (null pour un ajout pur).</param>
/// <param name="AfterText">Texte proposé (null pour une suppression pure).</param>
/// <param name="Editable">True si l'utilisateur peut éditer AfterText avant d'appliquer.</param>
public record SpecDiffHunkDto(
    int OpIndex,
    string Op,
    string ChangeType,
    string Label,
    string? SectionName,
    string? BeforeText,
    string? AfterText,
    bool Editable);

/// <summary>
/// Diff complet d'une proposition contre la spec courante de la session.
/// </summary>
/// <param name="ProposalId">Identifiant de la proposition.</param>
/// <param name="BaseSpecContent">Contenu courant de la spec (Session.CurrentSpecContent).</param>
/// <param name="BaseSpecHash">Hash de base enregistré sur la proposition.</param>
/// <param name="HashMatchesCurrent">False si la spec a changé depuis la proposition (conflit).</param>
/// <param name="Hunks">Liste ordonnée des changements.</param>
public record SpecProposalDiffDto(
    int ProposalId,
    string BaseSpecContent,
    string BaseSpecHash,
    bool HashMatchesCurrent,
    List<SpecDiffHunkDto> Hunks);
