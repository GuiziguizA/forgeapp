using System.Text.Json;
using System.Text.RegularExpressions;
using Forge.Application.DTOs;
using Forge.Application.Exceptions;

namespace Forge.Application.Services;

/// <summary>
/// Service pur (sans injection d'infrastructure) qui applique un tableau d'opérations JSON-ops
/// sur un contenu Markdown SPEC.md et retourne le Markdown modifié.
/// Algorithme défini dans ADR-015. Format JSON défini dans ADR-012.
/// </summary>
public class SpecOperationApplier
{
    // Patterns d'items reconnus (RG/CA/H/Q suivis d'un ou plusieurs chiffres)
    private static readonly Regex ItemPattern =
        new(@"^\s*-\s+\*\*(RG|CA|H|Q)(\d+)\*\*\s*[—–-]", RegexOptions.Compiled);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Parse operationsJson et applique les opérations sur currentMarkdown.
    /// Comportement transactionnel : si une opération échoue, retourne currentMarkdown intact.
    /// </summary>
    public string Apply(string currentMarkdown, SpecOperationsDto ops)
    {
        // Normaliser les fins de ligne
        var normalized = currentMarkdown.Replace("\r\n", "\n");
        var blocks = ParseBlocks(normalized);

        // Copie pour comportement transactionnel en mémoire
        var workingBlocks = blocks.Select(b => b.Clone()).ToList();

        foreach (var op in ops.Operations)
        {
            ApplyOperation(workingBlocks, op);
        }

        return RecomposeMardkown(workingBlocks);
    }

    /// <summary>
    /// Calcule, pour chaque opération, un hunk de diff (avant/après + catégorie) destiné à
    /// l'affichage merge-request dans le panneau Spécification. Tolérant : si une cible n'existe
    /// pas, le hunk est produit en mode dégradé (BeforeText null) sans lever d'exception —
    /// l'erreur réelle reste gérée à l'application (accept).
    /// </summary>
    public List<SpecDiffHunkDto> ComputeHunks(string currentMarkdown, SpecOperationsDto ops)
    {
        var blocks = ParseBlocks(currentMarkdown.Replace("\r\n", "\n"));
        var hunks = new List<SpecDiffHunkDto>();

        for (var i = 0; i < ops.Operations.Count; i++)
        {
            var op = ops.Operations[i];
            hunks.Add(BuildHunk(blocks, i, op));
        }

        return hunks;
    }

    private static SpecDiffHunkDto BuildHunk(List<MarkdownBlock> blocks, int index, SpecOperationDto op)
    {
        switch (op.Op)
        {
            case "add_section":
                return new SpecDiffHunkDto(index, op.Op, "add", op.Name ?? "?", op.Name, null, op.Content, true);

            case "append_to_section":
                return new SpecDiffHunkDto(index, op.Op, "add", op.Name ?? "?", op.Name, null, op.Content, true);

            case "replace_section":
                return new SpecDiffHunkDto(
                    index, op.Op, "modify", op.Name ?? "?", op.Name,
                    GetSectionBody(blocks, op.Name), op.Content, true);

            case "update_item":
            {
                var label = $"{op.Id} — {op.Section}";
                return new SpecDiffHunkDto(
                    index, op.Op, "modify", label, op.Section,
                    GetItemLine(blocks, op.Section, op.Id), op.Content, true);
            }

            case "delete_item":
            {
                var label = $"{op.Id} — {op.Section}";
                return new SpecDiffHunkDto(
                    index, op.Op, "delete", label, op.Section,
                    GetItemLine(blocks, op.Section, op.Id), null, false);
            }

            default:
                return new SpecDiffHunkDto(index, op.Op, "modify", op.Op, op.Name ?? op.Section, null, op.Content, false);
        }
    }

    /// <summary>Corps d'une section (lignes après le header `## Name`), ou null si introuvable.</summary>
    private static string? GetSectionBody(List<MarkdownBlock> blocks, string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var block = blocks.FirstOrDefault(b => b.Type == MarkdownBlockType.Section && b.Name == name);
        if (block == null || block.Lines.Count <= 1) return block == null ? null : string.Empty;
        return string.Join("\n", block.Lines.Skip(1)).Trim('\n');
    }

    /// <summary>Ligne courante d'un item (RG/CA/H/Q) dans une section, ou null si introuvable.</summary>
    private static string? GetItemLine(List<MarkdownBlock> blocks, string? section, string? id)
    {
        if (string.IsNullOrWhiteSpace(section) || string.IsNullOrWhiteSpace(id)) return null;
        var block = blocks.FirstOrDefault(b => b.Type == MarkdownBlockType.Section && b.Name == section);
        if (block == null) return null;

        var match = Regex.Match(id, @"^(RG|CA|H|Q)(\d+)$");
        if (!match.Success) return null;
        var prefix = match.Groups[1].Value;
        var number = match.Groups[2].Value;

        foreach (var line in block.Lines)
        {
            var lineMatch = ItemPattern.Match(line);
            if (lineMatch.Success && lineMatch.Groups[1].Value == prefix && lineMatch.Groups[2].Value == number)
                return line;
        }
        return null;
    }

    private static List<MarkdownBlock> ParseBlocks(string content)
    {
        var blocks = new List<MarkdownBlock>();
        MarkdownBlock? current = null;
        var lines = content.Split('\n');

        foreach (var line in lines)
        {
            if (line.StartsWith("## "))
            {
                if (current != null) blocks.Add(current);
                current = new MarkdownBlock(MarkdownBlockType.Section, line[3..].Trim(), new List<string> { line });
            }
            else if (current != null)
            {
                current.Lines.Add(line);
            }
            else
            {
                // Lignes avant la première section ## (preamble : titre #, tagline, etc.)
                if (blocks.Count == 0 || blocks[^1].Type != MarkdownBlockType.Preamble)
                    blocks.Add(new MarkdownBlock(MarkdownBlockType.Preamble, null, new List<string>()));
                blocks[^1].Lines.Add(line);
            }
        }

        if (current != null) blocks.Add(current);
        return blocks;
    }

    private static void ApplyOperation(List<MarkdownBlock> blocks, SpecOperationDto op)
    {
        switch (op.Op)
        {
            case "add_section":
                ApplyAddSection(blocks, op);
                break;
            case "replace_section":
                ApplyReplaceSection(blocks, op);
                break;
            case "append_to_section":
                ApplyAppendToSection(blocks, op);
                break;
            case "update_item":
                ApplyUpdateItem(blocks, op);
                break;
            case "delete_item":
                ApplyDeleteItem(blocks, op);
                break;
            default:
                throw new SpecOperationException($"Unknown operation '{op.Op}'.");
        }
    }

    private static void ApplyAddSection(List<MarkdownBlock> blocks, SpecOperationDto op)
    {
        if (string.IsNullOrWhiteSpace(op.Name))
            throw new SpecOperationException("add_section requires a non-empty 'name' field.");
        if (string.IsNullOrWhiteSpace(op.Content))
            throw new SpecOperationException("add_section requires a non-empty 'content' field.");

        // Si la section existe déjà, c'est une erreur
        if (blocks.Any(b => b.Type == MarkdownBlockType.Section && b.Name == op.Name))
            throw new SpecOperationException(
                $"Section '{op.Name}' already exists — use replace_section or append_to_section.");

        var contentLines = op.Content.Replace("\r\n", "\n").Split('\n').ToList();
        var newBlock = new MarkdownBlock(MarkdownBlockType.Section, op.Name,
            new List<string> { $"## {op.Name}", "" }.Concat(contentLines).ToList());

        var insertIndex = DetermineInsertIndex(blocks, op.Position);
        blocks.Insert(insertIndex, newBlock);
    }

    private static int DetermineInsertIndex(List<MarkdownBlock> blocks, string? position)
    {
        if (string.IsNullOrWhiteSpace(position) || position == "end")
            return blocks.Count;

        if (position.StartsWith("after:"))
        {
            var refName = position["after:".Length..];
            var refIndex = blocks.FindIndex(b => b.Type == MarkdownBlockType.Section && b.Name == refName);
            if (refIndex < 0) return blocks.Count; // Warning gracieux — insert à la fin
            return refIndex + 1;
        }

        if (position.StartsWith("before:"))
        {
            var refName = position["before:".Length..];
            var refIndex = blocks.FindIndex(b => b.Type == MarkdownBlockType.Section && b.Name == refName);
            if (refIndex < 0) return blocks.Count;
            return refIndex;
        }

        return blocks.Count;
    }

    private static void ApplyReplaceSection(List<MarkdownBlock> blocks, SpecOperationDto op)
    {
        if (string.IsNullOrWhiteSpace(op.Name))
            throw new SpecOperationException("replace_section requires a non-empty 'name' field.");
        if (string.IsNullOrWhiteSpace(op.Content))
            throw new SpecOperationException("replace_section requires a non-empty 'content' field.");

        var block = FindSection(blocks, op.Name);
        var contentLines = op.Content.Replace("\r\n", "\n").Split('\n').ToList();
        block.Lines.Clear();
        block.Lines.Add($"## {op.Name}");
        block.Lines.Add(string.Empty);
        block.Lines.AddRange(contentLines);
    }

    private static void ApplyAppendToSection(List<MarkdownBlock> blocks, SpecOperationDto op)
    {
        if (string.IsNullOrWhiteSpace(op.Name))
            throw new SpecOperationException("append_to_section requires a non-empty 'name' field.");
        if (string.IsNullOrWhiteSpace(op.Content))
            throw new SpecOperationException("append_to_section requires a non-empty 'content' field.");

        // DEC-20260608-1230: append_to_section permissif. Si la section n'existe pas, on la crée
        // (sémantique "mkdir -p"). Évite que Claude doive être 100% précis sur la présence des sections.
        var block = blocks.FirstOrDefault(b => b.Type == MarkdownBlockType.Section && b.Name == op.Name);
        if (block == null)
        {
            ApplyAddSection(blocks, op with { Position = "end" });
            return;
        }

        // Assurer une ligne vide de séparation si la dernière ligne n'est pas vide
        if (block.Lines.Count > 0 && !string.IsNullOrWhiteSpace(block.Lines[^1]))
            block.Lines.Add(string.Empty);

        var contentLines = op.Content.Replace("\r\n", "\n").Split('\n');
        block.Lines.AddRange(contentLines);
    }

    private static void ApplyUpdateItem(List<MarkdownBlock> blocks, SpecOperationDto op)
    {
        if (string.IsNullOrWhiteSpace(op.Section))
            throw new SpecOperationException("update_item requires a non-empty 'section' field.");
        if (string.IsNullOrWhiteSpace(op.Id))
            throw new SpecOperationException("update_item requires a non-empty 'id' field.");
        if (string.IsNullOrWhiteSpace(op.Content))
            throw new SpecOperationException("update_item requires a non-empty 'content' field.");

        var block = FindSection(blocks, op.Section);
        var lineIndex = FindItemLineIndex(block, op.Id);
        block.Lines[lineIndex] = op.Content;
    }

    private static void ApplyDeleteItem(List<MarkdownBlock> blocks, SpecOperationDto op)
    {
        if (string.IsNullOrWhiteSpace(op.Section))
            throw new SpecOperationException("delete_item requires a non-empty 'section' field.");
        if (string.IsNullOrWhiteSpace(op.Id))
            throw new SpecOperationException("delete_item requires a non-empty 'id' field.");

        var block = FindSection(blocks, op.Section);
        var lineIndex = FindItemLineIndex(block, op.Id);
        block.Lines.RemoveAt(lineIndex);
    }

    private static MarkdownBlock FindSection(List<MarkdownBlock> blocks, string name)
    {
        var block = blocks.FirstOrDefault(b => b.Type == MarkdownBlockType.Section && b.Name == name);
        if (block == null)
            throw new SpecOperationException($"Section '{name}' not found.");
        return block;
    }

    private static int FindItemLineIndex(MarkdownBlock block, string id)
    {
        // Décompose l'id en type (RG/CA/H/Q) et numéro
        var match = Regex.Match(id, @"^(RG|CA|H|Q)(\d+)$");
        if (!match.Success)
            throw new SpecOperationException($"Item id '{id}' does not match expected pattern (RG|CA|H|Q)\\d+.");

        var prefix = match.Groups[1].Value;
        var number = match.Groups[2].Value;

        for (var i = 0; i < block.Lines.Count; i++)
        {
            var lineMatch = ItemPattern.Match(block.Lines[i]);
            if (lineMatch.Success &&
                lineMatch.Groups[1].Value == prefix &&
                lineMatch.Groups[2].Value == number)
            {
                return i;
            }
        }

        throw new SpecOperationException($"Item '{id}' not found in section '{block.Name}'.");
    }

    private static string RecomposeMardkown(List<MarkdownBlock> blocks)
    {
        var parts = new List<string>();

        for (var i = 0; i < blocks.Count; i++)
        {
            var block = blocks[i];
            var blockContent = string.Join("\n", block.Lines);

            if (i > 0 && block.Type == MarkdownBlockType.Section)
            {
                // Ligne vide entre sections
                parts.Add(string.Empty);
            }

            parts.Add(blockContent);
        }

        return string.Join("\n", parts).TrimEnd() + "\n";
    }
}

internal enum MarkdownBlockType { Preamble, Section }

internal class MarkdownBlock
{
    public MarkdownBlockType Type { get; }
    public string? Name { get; }
    public List<string> Lines { get; }

    public MarkdownBlock(MarkdownBlockType type, string? name, List<string> lines)
    {
        Type = type;
        Name = name;
        Lines = lines;
    }

    public MarkdownBlock Clone() => new(Type, Name, new List<string>(Lines));
}
