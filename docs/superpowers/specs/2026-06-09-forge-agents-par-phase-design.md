# Design — Forge : agents paramétrables par phase (Bloc A)

> Date : 2026-06-09
> Statut : design validé (brainstorming), en attente de relecture utilisateur avant plan d'implémentation.
> Périmètre : **Bloc A** d'une évolution en 4 blocs (A → B → C → D). Voir §10.

## 1. Contexte & problème

Forge pilote aujourd'hui la phase `spec` du pipeline `/forge:*`. Le comportement de
l'assistant est dicté par **une unique chaîne statique**, `Claude.AppendSystemPrompt`,
définie dans [`appsettings.Development.json`](../../../src/Forge.Api/appsettings.Development.json)
et passée au binaire via `--append-system-prompt` par
[`ClaudeProcessRunner`](../../../src/Forge.Infrastructure/Claude/ClaudeProcessRunner.cs).

Limites actuelles :

- **Un seul comportement possible** pour toutes les sessions : le persona et les instructions
  sont figés dans la config, non éditables sans toucher `appsettings`.
- **Modèle non paramétrable** : aucune clé `Model` n'est exposée ; le binaire `claude` utilise
  son défaut.
- **Pas de notion de phase** : impossible d'associer un comportement différent à une étape
  différente du pipeline (design, prototype…). C'est le verrou que ce bloc lève.

Ce bloc est un **socle** : son bénéfice direct est modeste (prompt éditable + modèle
configurable), mais il introduit l'abstraction `AgentProfile` dont dépendent les blocs B
(pipeline de phases), C (prototype front) et D (design systems via MCP).

## 2. Objectif

Remplacer la chaîne statique par des **profils d'agent** déclaratifs, sélectionnables par
phase, sans changer le comportement observable de la phase `spec` existante (refactor à
iso-fonctionnalité + point d'extension).

Réussi quand : le profil `spec` est externalisé dans un fichier versionné, le flux Claude le
consomme, le modèle est paramétrable, et la phase `spec` produit **exactement** les mêmes
propositions JSON-ops qu'avant (non-régression).

## 3. Décisions tranchées (brainstorming)

- **D1 — Un agent = un profil de prompt.** Persona (system prompt) + modèle + réglages.
  On **n'invoque pas** les vrais skills `/forge:*` (pas de working-dir projet, pas d'accès
  filesystem aux skills). Continuité directe du mécanisme `--append-system-prompt` existant.
- **D2 — Stockage en fichiers Markdown versionnés.** Un profil = un fichier `.md` à
  frontmatter YAML, lu au démarrage du backend. Choisi pour : versioning git natif,
  cohérence avec les agents `forge:*` (qui sont déjà des `.md`), zéro CRUD/migration.
  *Tradeoff assumé* : pas d'édition depuis l'UI en MVP (reportée — voir §10).
- **D3 — Le system prompt reste statique** (conforme à
  [DEC-20260608-0945](../../../.forge/decisions/DEC-20260608-0945-injection-spec-courante-via-stdin.md)).
  Le contenu dynamique (SPEC.md courant + `baseSpecHash`) continue d'être injecté via **stdin**
  par `ClaudeStreamService.BuildPrompt`. Le profil ne porte que la partie statique.

## 4. Anatomie d'un profil

Fichier `agents/<key>.md` :

```markdown
---
key: spec                       # identifiant stable, unique (= nom de fichier)
displayName: Analyste produit   # libellé affichable
phase: spec                     # phase à laquelle ce profil s'applique
model:                          # ex. claude-opus-4-8 ; vide = défaut du binaire claude
---
Tu es l'assistant produit du studio Forge. Ta mission : co-construire une SPÉCIFICATION…
(corps = system prompt statique complet, incluant le schéma JSON-ops actuel)
```

Champs **réservés dans le schéma mais non câblés en MVP** (documentés pour éviter une
rupture de format quand les blocs suivants arriveront) :

- `allowedMcp` — liste de serveurs MCP autorisés pour ce profil (Bloc D).
- `workingDir` — mode de répertoire de travail (réservé si on évolue un jour vers de vrais skills).

## 5. Composants & responsabilités

| Unité | Responsabilité | Couche | Dépend de |
|---|---|---|---|
| `AgentProfile` | Objet de config immuable : `Key`, `DisplayName`, `Phase`, `Model?`, `SystemPrompt` | Application | — |
| `IAgentProfileProvider` | Contrat : `GetByPhase(string phase)`, `GetByKey(string key)`, `All()` | Application | `AgentProfile` |
| `FileAgentProfileProvider` | Implémentation : lit `agents/*.md`, parse frontmatter + corps, met en cache au démarrage | Infrastructure | `IAgentProfileProvider`, `AgentOptions` |
| `AgentOptions` | Options : `ProfilesDirectory` (chemin), valeur par défaut résolue relativement à l'app | Infrastructure | — |
| `ClaudeStreamService` (modifié) | Résout le profil de la phase courante, transmet `SystemPrompt` + `Model` au runner | Application | `IAgentProfileProvider` |
| `IClaudeRunner` / `ClaudeProcessRunner` (modifié) | Reçoit `systemPrompt` + `model?` en paramètres au lieu de lire `ClaudeOptions.AppendSystemPrompt` | Infrastructure | — |

**Frontmatter** : le bloc YAML ne contient que des scalaires simples → parsing maison léger
(`---` … `---` puis `clé: valeur`) suffit ; pas de dépendance YamlDotNet imposée. Tranché au plan.

**Disponibilité à l'exécution** : le dossier `agents/` est marqué `CopyToOutputDirectory` dans
le `.csproj` de l'API (ou pointé par `AgentOptions.ProfilesDirectory`), pour être présent à côté
du binaire publié.

## 6. Flux d'exécution (phase spec, MVP)

1. L'utilisateur envoie un message → `ClaudeStreamService.StreamAsync(sessionId)`.
2. Le service détermine la phase de la session. **En MVP Bloc A, la phase est constante `spec`**
   (le champ Phase persistant et la transition multi-phases sont du Bloc B).
3. `profile = provider.GetByPhase("spec")`.
4. `BuildPrompt(history, currentSpec, baseSpecHash)` inchangé (spec injectée via stdin — D3).
5. `runner.RunAsync(prompt, sessionId, systemPrompt: profile.SystemPrompt, model: profile.Model, ct)`.
6. `ClaudeProcessRunner` ajoute `--append-system-prompt {systemPrompt}` et, si `model` non vide,
   `--model {model}`. Le reste (stdin, whitelist env, lifecycle process) est inchangé.
7. Détection question vs proposition JSON-ops : **inchangée** (ADR-013).

## 7. Migration de l'existant

- Créer `agents/spec.md` dont le corps reprend **mot pour mot** la valeur actuelle de
  `Claude.AppendSystemPrompt` (appsettings.Development.json, ligne 32), frontmatter
  `key: spec`, `phase: spec`, `model:` vide.
- Retirer `AppendSystemPrompt` de `ClaudeOptions` et de `appsettings*.json` (la source de vérité
  devient le fichier de profil). Garder `BinaryPath`, `TimeoutSeconds`, `AllowedEnvVars`.
- Adapter l'injection de dépendances ([`DependencyInjection`](../../../src/Forge.Infrastructure/DependencyInjection.cs))
  pour enregistrer `IAgentProfileProvider` + `AgentOptions`.

## 8. Périmètre MVP du Bloc A

**Dans le scope :**

- Schéma de profil `.md` + `AgentProfile` + `IAgentProfileProvider` + `FileAgentProfileProvider`.
- Refactor de `ClaudeStreamService` et `IClaudeRunner`/`ClaudeProcessRunner` pour consommer le profil.
- Extraction fidèle du profil `spec` depuis l'existant (non-régression).
- Paramètre `--model` câblé (optionnel par profil).
- Tests (voir §9).

**Hors scope (blocs suivants ou évolutions) :**

- UI d'édition / création de profils (resterait à concevoir si besoin — base + écran d'admin).
- Champ `Phase` persistant sur `Session` et transition de phases → **Bloc B**.
- Choix de l'agent à la création de session → extension naturelle post-A, non requise ici.
- `allowedMcp` réellement appliqué → **Bloc D**.
- Édition multi-fichiers / prototype → **Bloc C**.

## 9. Tests

- **Provider** : charge N profils depuis un dossier de test, parse correctement frontmatter
  (key, displayName, phase, model vide vs renseigné) et corps ; `GetByPhase`/`GetByKey`
  renvoient le bon profil ; erreur claire si dossier absent ou fichier mal formé.
- **Runner** : avec un `systemPrompt` et un `model` donnés, les arguments CLI construits
  contiennent `--append-system-prompt <prompt>` et `--model <model>` ; sans `model`,
  l'argument `--model` est absent.
- **Non-régression spec** : un test de `ClaudeStreamService` (via `FakeClaudeRunner`) vérifie
  que le profil `spec` est résolu et que la détection JSON-ops fonctionne comme avant.
- Réutiliser les fakes existants ([`FakeClaudeRunner`](../../../tests/Forge.Api.Tests/Fakes/FakeClaudeRunner.cs)).

## 10. Liens vers les autres blocs

- **Bloc B — Pipeline multi-phases** : ajoute `Session.Phase` + transitions ; alors
  `GetByPhase` est appelé avec la phase réelle au lieu de `"spec"` en dur.
- **Bloc C — Prototype front** : nouvelle phase `prototype` + nouveau profil ; réutilise le
  mécanisme de versioning (snapshots immuables + propositions).
- **Bloc D — Design systems via MCP** : active le champ `allowedMcp` du profil et configure
  les serveurs MCP côté process `claude`.

## 11. Risques & points de vigilance

- **Non-régression du prompt spec** : la migration doit être au caractère près (le schéma
  JSON-ops est sensible : noms de sections exacts, casse, accents). Test de garde requis.
- **Présence du dossier `agents/` à l'exécution** : vérifier la copie en sortie de build /
  le chemin configuré, sinon le provider échoue au démarrage (préférer un échec explicite
  et précoce à un fallback silencieux).
- **Confidentialité** : le prompt sort de `appsettings` vers un `.md` versionné — même statut
  qu'aujourd'hui (déjà committé, sans secret). Noté dans [REVIEW-20260608](../../../.forge/review/REVIEW-20260608.md).
