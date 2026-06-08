# ADR-012 — Format JSON-ops et JSON Schema

**Statut** : Accepté  
**Date** : 2026-06-08  
**Décision de référence** : D6 (format JSON structuré, validation de H5)

---

## Contexte

D6 valide H5 et décide que les propositions de modification sont exprimées en JSON structuré plutôt qu'en diff textuel. Les 5 opérations listées dans la spec doivent être formalisées avec un JSON Schema validé côté backend. Un fallback dégradé est requis si Claude produit un JSON invalide. La sécurité (Claude produisant un JSON malicieux qui supprime tout le contenu) doit être adressée.

---

## Décision

### Les 5 opérations

**`add_section`** — Ajoute une nouvelle section `## name` au document.  
Champs requis : `op`, `name`, `content`.  
Champ optionnel : `position` (format "after:NomSection" ou "before:NomSection" ou "end"). Défaut : "end".

**`replace_section`** — Remplace l'intégralité du contenu d'une section existante.  
Champs requis : `op`, `name`, `content`.

**`append_to_section`** — Ajoute du contenu à la fin d'une section existante (utile pour ajouter un item à une liste).  
Champs requis : `op`, `name`, `content`.

**`update_item`** — Met à jour la ligne d'un item identifié par son identifiant textuel (ex : "RG7", "CA3") dans une section donnée.  
Champs requis : `op`, `section`, `id`, `content`.

**`delete_item`** — Supprime la ligne d'un item identifié par son `id` dans une section.  
Champs requis : `op`, `section`, `id`.

### JSON Schema formel

```json
{
  "$schema": "https://json-schema.org/draft/2020-12/schema",
  "$id": "https://forge.internal/schemas/spec-ops/v1",
  "title": "SpecOpsProposal",
  "type": "object",
  "required": ["baseSpecHash", "operations"],
  "additionalProperties": false,
  "properties": {
    "baseSpecHash": {
      "type": "string",
      "minLength": 64,
      "maxLength": 64,
      "description": "SHA-256 hex du contenu SPEC.md au moment de la génération"
    },
    "operations": {
      "type": "array",
      "minItems": 1,
      "maxItems": 20,
      "items": { "$ref": "#/$defs/operation" }
    }
  },
  "$defs": {
    "operation": {
      "type": "object",
      "required": ["op"],
      "discriminator": { "propertyName": "op" },
      "oneOf": [
        { "$ref": "#/$defs/AddSection" },
        { "$ref": "#/$defs/ReplaceSection" },
        { "$ref": "#/$defs/AppendToSection" },
        { "$ref": "#/$defs/UpdateItem" },
        { "$ref": "#/$defs/DeleteItem" }
      ]
    },
    "AddSection": {
      "type": "object",
      "required": ["op", "name", "content"],
      "additionalProperties": false,
      "properties": {
        "op":       { "const": "add_section" },
        "name":     { "type": "string", "minLength": 1 },
        "content":  { "type": "string", "minLength": 1 },
        "position": { "type": "string" }
      }
    },
    "ReplaceSection": {
      "type": "object",
      "required": ["op", "name", "content"],
      "additionalProperties": false,
      "properties": {
        "op":      { "const": "replace_section" },
        "name":    { "type": "string", "minLength": 1 },
        "content": { "type": "string", "minLength": 1 }
      }
    },
    "AppendToSection": {
      "type": "object",
      "required": ["op", "name", "content"],
      "additionalProperties": false,
      "properties": {
        "op":      { "const": "append_to_section" },
        "name":    { "type": "string", "minLength": 1 },
        "content": { "type": "string", "minLength": 1 }
      }
    },
    "UpdateItem": {
      "type": "object",
      "required": ["op", "section", "id", "content"],
      "additionalProperties": false,
      "properties": {
        "op":      { "const": "update_item" },
        "section": { "type": "string", "minLength": 1 },
        "id":      { "type": "string", "pattern": "^(RG|CA|H|Q)\\d+$" },
        "content": { "type": "string", "minLength": 1 }
      }
    },
    "DeleteItem": {
      "type": "object",
      "required": ["op", "section", "id"],
      "additionalProperties": false,
      "properties": {
        "op":      { "const": "delete_item" },
        "section": { "type": "string", "minLength": 1 },
        "id":      { "type": "string", "pattern": "^(RG|CA|H|Q)\\d+$" }
      }
    }
  }
}
```

### Validation backend

La validation JSON Schema est effectuée par `SpecOperationApplier` lors de la phase d'apply (pas à la persistance). La librairie recommandée est `JsonSchema.Net` (NuGet — compatible .NET 8, supporte draft 2020-12). Erreur de validation → `SpecOperationException` avec le chemin JSON Schema en erreur → HTTP 422 au frontend.

**Limite `maxItems: 20`** : une proposition avec plus de 20 opérations serait un signal d'hallucination ou d'abus. Rejeté avec message explicite. Valeur ajustable en configuration si besoin.

**Pattern `id` restreint** : `^(RG|CA|H|Q)\d+$` — les identifiants reconnus sont RG, CA, H (hypothèses), Q (questions ouvertes). Toute tentative d'`update_item` ou `delete_item` avec un `id` hors pattern est rejetée à la validation.

### Fallback dégradé (D6)

Si Claude produit un JSON invalide (parse impossible) :
1. Logger `Warning ClaudeRunner.InvalidJsonProposal { SessionId, ResponseLength, ParseError }`
2. Persister le `Message(assistant)` avec le contenu brut
3. Émettre SSE `event:complete` ordinaire (pas `event:proposal`)
4. Le frontend traite comme message texte — boutons MVP "→ Spec (remplacer/ajouter)" disponibles

Ce fallback garantit qu'un défaut LLM ne bloque jamais l'utilisateur (D6 "Pas de blocage en cas de défaut LLM").

---

## Justification

**JSON Schema draft 2020-12 avec `oneOf` discriminant** : permet la validation structurelle sans code custom. Le pattern `op` est le discriminant naturel. `additionalProperties: false` sur chaque variante prévient les champs parasites injectés par Claude.

**`maxItems: 20`** : garde-fou contre une hallucination massive. D4 autorise les multi-sections, mais une proposition saine ne dépasse pas quelques opérations (ajouter RG8 + CA8 correspondant = 2 opérations).

**Pattern `id` restreint** : protège contre `delete_item` avec `id: "Objectif"` ou `id: "## Règles métier"` — des tentatives d'effacement de section entière via la mauvaise opération. La seule façon de toucher une section entière est `replace_section` ou `add_section` qui sont sémantiquement clairs.

**Validation à l'apply, pas à la persistance** : la proposition est stockée telle que Claude l'a générée (traçabilité, CA8). La validation n'est faite qu'à l'apply. Si l'utilisateur est passé en mode Editable et a corrigé le JSON, c'est le JSON corrigé qui est validé et appliqué.

### Sécurité — Claude produit un JSON malicieux

Deux scénarios principaux :

**Scénario 1 : `replace_section` global sur "Objectif" avec contenu vide** — techniquement valide selon le schéma (content minLength 1, donc pas vide). Contre-mesure : le guard `minLength: 1` bloque le contenu vide. Pour le contenu absurde (ex : "HACKED"), aucun filtre technique — c'est l'utilisateur qui valide visuellement le diff en mode Expanded avant d'accepter. L'Accept est toujours explicite (RG3, D5). Si Claude produit du contenu incohérent, l'utilisateur rejette.

**Scénario 2 : suite de `delete_item` supprimant tous les CA** — le schéma l'autorise techniquement. Garde-fous : (a) `maxItems: 20` limite l'ampleur, (b) le mode Compact de la carte affiche `- CA1, - CA2, - CA3...` clairement avec badges rouges, (c) l'utilisateur voit visuellement que "tout est supprimé" et rejette. (d) Si accepté par erreur, le versioning manuel permet un rollback via `GET /spec-versions` pour récupérer l'ancienne version.

**Scénario 3 : injection de Markdown malicieux dans `content`** — le `content` est du Markdown inséré dans la textarea. Il est affiché dans un `<pre>` ou texte brut (pas de rendu HTML). Aucun risque XSS côté Angular si l'affichage reste en `pre-wrap` (comportement actuel de la textarea) et non en `innerHTML`.

Conclusion : les risques sont acceptables pour un produit mono-utilisateur où l'utilisateur est le seul décideur de l'apply. La ligne de défense principale est le gate utilisateur (RG3), pas la validation technique.

---

## Alternatives écartées

- **Diff textuel brut (unified diff format)** : difficile à parser et appliquer côté backend sans librairie externe. Fragile aux variations de numérotation de lignes. Pas de sémantique (on ne sait pas si on ajoute un item ou remplace une section). Écarté (D6 tranche définitivement).
- **GraphQL-like operations (ADD, REMOVE, REPLACE sur un AST)** : over-ingénierie. Le JSON-ops est already ad-hoc mais suffisamment structuré. Écarté.
- **Opération `delete_section`** : absente de D6 volontairement. La suppression d'une section entière est un acte destructif grave. Si besoin, l'utilisateur doit passer par `replace_section` avec un `content` indiquant "Section supprimée" — forçant la conscience de l'acte. Écarté du schéma.
- **Validation JSON Schema à la persistance** : rend la persistance bloquante sur des erreurs de validation Claude. Le fallback dégradé serait impossible (on ne pourrait pas stocker un JSON invalide pour le tracer). Écarté.

---

## Impact

**Sur le code** :
- Forge.Application : `SpecOperationApplier` consomme le JSON Schema pour la validation. NuGet `JsonSchema.Net` à ajouter.
- `ClaudeOptions.AppendSystemPrompt` : le schéma simplifié (exemples des 5 ops) est injecté dans le system prompt (~500 tokens supplémentaires — voir ADR-013).

**Sur la sécurité** : voir section dédiée ci-dessus. Risque résiduel accepté pour MVP mono-utilisateur.

**Sur les tests** :
- Tests unitaires `SpecOperationApplier` : un test par op valide + tests d'erreur (op inconnue, champs manquants, id hors pattern, maxItems dépassé, section inexistante, item inexistant).
- Test fallback dégradé : `ClaudeStreamService` avec IClaudeRunner retournant un JSON invalide → event:complete émis, pas event:proposal.

**Sur le déploiement** : `JsonSchema.Net` à référencer dans `Forge.Application.csproj`. Version : pinned à la version LTS disponible au moment du build.
