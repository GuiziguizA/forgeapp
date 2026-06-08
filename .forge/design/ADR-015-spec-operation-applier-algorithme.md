# ADR-015 — `SpecOperationApplier` : algorithme

**Statut** : Accepté  
**Date** : 2026-06-08  
**Décisions de référence** : D6 (JSON-ops), RG8 (structure canonique SPEC.md)

---

## Contexte

Le service `SpecOperationApplier` (couche Application) reçoit un contenu Markdown SPEC.md et un tableau JSON d'opérations, et retourne le Markdown modifié. Il doit gérer les 5 opérations de D6, respecter la structure canonique RG8 (sections `## `, items `- **RGN** —`, `- **CAN** —`), et lever des exceptions descriptives sur tout cas d'erreur sans silencieusement corrompre le document.

---

## Décision

### Phase 1 — Validation JSON Schema

Avant tout traitement, valider le JSON des opérations contre le schéma formel (ADR-012) via `JsonSchema.Net`. Si invalide → `SpecOperationException("Schema validation failed: <path> — <message>")`.

### Phase 2 — Parsing du Markdown en blocs

Algorithme de parsing ligne par ligne (O(n)) :

```
blocs = []
bloc_courant = null

POUR CHAQUE ligne dans specContent.Split('\n') :
  SI ligne commence par "## " :
    SI bloc_courant != null : ajouter bloc_courant à blocs
    bloc_courant = Bloc { type=Section, name=ligne[3..].Trim(), lines=[ligne] }
  SINON SI bloc_courant != null :
    ajouter ligne à bloc_courant.lines
  SINON :
    SI blocs est vide ET bloc_courant est null :
      créer un bloc { type=Preamble, lines=[ligne] } pour les lignes avant la première ##
      (ex : # SPEC — Titre, > description)

SI bloc_courant != null : ajouter à blocs
```

Résultat : liste ordonnée de `MarkdownBlock` :
- `Preamble` : lignes avant la première section `##` (le titre `#`, le tagline, etc.)
- `Section` : commence par `## <name>`, contient toutes les lignes jusqu'à la prochaine `##`

Chaque `Section` identifie ses items via les patterns :
- `^\s*-\s+\*\*RG(\d+)\*\*\s*[—–-]` → item type RG, id = "RG" + captured group
- `^\s*-\s+\*\*CA(\d+)\*\*\s*[—–-]` → item type CA
- `^\s*-\s+\*\*H(\d+)\*\*\s*[—–-]` → item type H
- `^\s*-\s+\*\*Q(\d+)\*\*\s*[—–-]` → item type Q

Ces patterns sont compilés une fois en `static readonly Regex` dans le service.

### Phase 3 — Application des opérations (séquentielle)

Chaque opération modifie la liste de blocs en place. L'ordre d'application est l'ordre du tableau JSON. Les modifications sont cumulatives (op N voit le résultat de op N-1).

**`add_section`** :
```
Chercher bloc Section avec name == op.name
SI trouvé : lève SpecOperationException("Section '{name}' already exists — use replace_section or append_to_section")
Déterminer position d'insertion :
  "after:<SectionName>" → index du bloc de référence + 1
  "before:<SectionName>" → index du bloc de référence
  "end" ou null → fin de la liste
  Référence introuvable → log Warning, insérer à la fin (comportement gracieux)
Créer nouveau bloc Section { name=op.name, lines=["## " + op.name, "", ...op.content.Split('\n')] }
Insérer à l'index calculé
```

**`replace_section`** :
```
Trouver bloc Section avec name == op.name
SI non trouvé : lève SpecOperationException("Section '{name}' not found")
Remplacer bloc.lines par ["## " + op.name, ""] + op.content.Split('\n')
```

**`append_to_section`** :
```
Trouver bloc Section avec name == op.name
SI non trouvé : lève SpecOperationException("Section '{name}' not found")
Ajouter une ligne vide si la dernière ligne de bloc.lines n'est pas vide
Ajouter les lignes de op.content à bloc.lines
```

**`update_item`** :
```
Trouver bloc Section avec name == op.section
SI non trouvé : lève SpecOperationException("Section '{section}' not found")
Trouver dans bloc.lines l'index de la ligne correspondant au pattern item avec id == op.id
SI non trouvée : lève SpecOperationException("Item '{id}' not found in section '{section}'")
Remplacer la ligne à cet index par op.content
```

**`delete_item`** :
```
Trouver bloc Section avec name == op.section
SI non trouvé : lève SpecOperationException("Section '{section}' not found")
Trouver la ligne d'item avec id == op.id
SI non trouvée : lève SpecOperationException("Item '{id}' not found in section '{section}'")
Supprimer la ligne de bloc.lines
```

### Phase 4 — Recomposition du Markdown

Sérialiser les blocs dans l'ordre en joignant les lignes avec `\n`. Assurer une ligne vide entre chaque section (si la dernière ligne d'un bloc n'est pas vide, ajouter `\n` avant le prochain bloc). Retrimmer les espaces de fin de fichier.

Résultat : string Markdown avec les modifications appliquées. Retourné à `ApplySpecProposalCommand`.

### Comportement sur erreur

Toute `SpecOperationException` arrête le traitement de la séquence d'opérations. Les opérations précédemment appliquées (en mémoire) sont abandonnées — le Markdown original est retourné intact (pas d'état partiel). C'est un comportement transactionnel en mémoire (toutes les ops réussissent, ou aucune n'est retournée).

La `SpecOperationException` est mappée par `ApplySpecProposalCommand` en HTTP 422 avec le message détaillé. L'utilisateur voit l'erreur dans la `SpecProposalCard` (état error) et peut basculer en mode Editable pour corriger.

---

## Justification

**Regex sections `## ` (niveau 2 uniquement)** : RG8 impose que la structure canonique SPEC.md utilise des titres `## ` pour les sections. Le titre principal `# SPEC — ...` (niveau 1) et les éventuels niveaux `### ` (sous-sections) ne sont pas traités comme des sections cibles. Ce choix simplifie le parsing et est cohérent avec les exemples de D6 qui référencent "Règles métier", "Objectif" etc. — tous des `## ` dans la structure canonique.

**Parsing ligne par ligne sans librairie externe** : aucune librairie de parsing Markdown (Markdig, CommonMark) n'est nécessaire. La structure canonique SPEC.md est suffisamment prévisible pour un parsing regex. Cela évite une dépendance externe dans `Forge.Application` (qui est actuellement libre d'infrastructure) et garde le code testable unitairement sans mocking.

**Application séquentielle, pas parallèle** : D4 autorise plusieurs ops dans une proposition. L'ordre est sémantique : ajouter "RG8" puis ajouter "CA8 qui teste RG8" doit respecter l'ordre. L'application séquentielle est le seul choix correct.

**Comportement transactionnel en mémoire** : si op 1 réussit et op 2 échoue, le document retourné est l'original (pas op 1 partiellement appliquée). Cela évite un état corrompu dans la textarea spec. L'utilisateur corrige puis re-soumet.

**Recherche par nom de section case-sensitive** : les noms de sections dans le JSON-ops doivent correspondre exactement au SPEC.md (avec accents, casse). Claude est instruit de reprendre les noms exacts (ADR-013). En cas d'écart (ex : Claude écrit "Règles Métier" au lieu de "Règles métier"), l'exception `Section not found` est levée et l'utilisateur passe en mode Editable pour corriger.

**`add_section` échoue si section déjà existante** : évite les doublons de section. Si l'utilisateur veut compléter une section existante, il utilise `append_to_section`. Message d'erreur orientant vers la bonne opération.

---

## Cas limites traités

| Cas | Comportement |
|-----|-------------|
| SPEC.md vide | `add_section` crée la première section, les autres ops lèvent `Section not found` |
| Section avec lignes vides en fin | `append_to_section` remplace les vides de fin par le contenu + une ligne vide finale |
| Item `RG10` quand le pattern cherche `RG\d+` | Matche (pattern `\d+` sans borne) |
| Deux items avec le même `id` dans une section | Modifie uniquement le premier trouvé (cas anormal — structure SPEC.md invalide) |
| `position: "after:SectionInexistante"` pour `add_section` | Warning loggé, insertion en fin de document |
| Markdown avec CRLF (`\r\n`) | `Split('\n')` après `Replace("\r\n", "\n")` en prétraitement |
| `update_item` sur une ligne d'item multi-ligne | Seule la ligne de déclaration (celle qui matche le regex) est remplacée. Si l'item a une description sur les lignes suivantes, elles sont conservées (comportement conservateur) |

---

## Alternatives écartées

- **Utiliser `Markdig` pour parser le Markdown** : Markdig parse en AST (HTMLDocument), mais n'offre pas de round-trip fiable (AST → Markdown). La réécriture Markdig → Markdown perd le formatage. Écarté.
- **Manipulation par regex globales sur la chaîne** : les regex globales pour chercher et remplacer des sections sont fragiles (sections qui s'imbriquent ou contiennent des balises similaires). Le parsing en blocs est plus robuste. Écarté.
- **Approche "diff apply" classique** (libdiff, diff3) : ne comprend pas la sémantique SPEC (item vs section). Un diff textuel ne saurait pas distinguer `update_item RG7` de `replace_section Règles métier`. Écarté.
- **Stocker le SPEC.md en JSON structuré** (sections comme objets) : implique de migrer la représentation de tout le MVP. H1 stipule que le SPEC.md est un fichier unique Markdown côté front. Écarté.

---

## Impact

**Sur le code** :
- `Forge.Application/Services/SpecOperationApplier.cs` : service pur, pas d'injection. Constructeur vide. Méthode `Apply(string markdownContent, string operationsJson) : string`. Méthode `ApplyAndTransact(string markdownContent, List<SpecOperation> ops) : string` (version interne avec comportement transactionnel).
- `Forge.Domain/Exceptions/SpecOperationException.cs` : nouvelle exception de domaine
- Dépendance NuGet `JsonSchema.Net` dans `Forge.Application.csproj`

**Sur la sécurité** : le `operationsJson` provient de Claude (via `SpecProposal.OperationsJson`) ou de l'utilisateur (en mode Editable). La validation JSON Schema ADR-012 couvre les abus structurels. Le contenu Markdown injecté (`content`) n'est pas exécuté — c'est du texte inséré dans une string Markdown.

**Sur les tests** :
Tests unitaires exhaustifs dans `Forge.Application.Tests/Services/SpecOperationApplierTests.cs` :
- `add_section` : position after, before, end, section déjà existante
- `replace_section` : section existante, section introuvable
- `append_to_section` : section existante, section introuvable
- `update_item` : RG existant, CA existant, item introuvable, section introuvable
- `delete_item` : item existant, item introuvable
- Séquence multi-ops (D4) : add_section + append_to_section sur la même section
- Comportement transactionnel : op1 OK + op2 échoue → retourne l'original
- CRLF en entrée
- SPEC.md vide
