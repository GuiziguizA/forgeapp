# ADR-005 — Working directory et variables d'environnement du process `claude` enfant

**Statut** : Accepté  
**Date** : 2026-06-06

## Contexte

La spec (Q6, §5.1) soulève deux questions de sécurité liées au process enfant `claude` :
1. Quel working directory lui donner ? S'il hérite du working directory de l'API server, il a potentiellement accès au filesystem du projet, aux secrets, aux fichiers de config.
2. Quelles variables d'environnement lui transmettre ? Si on hérite tout l'environnement du process parent, des variables sensibles (`DB_PASSWORD`, `JIRA_API_TOKEN`, etc.) sont visibles par le process enfant et potentiellement par le CLI claude (qui peut lire l'environnement via des tools).

## Décision

Le process enfant `claude` reçoit :

**Working directory** : un répertoire neutre et dédié, configurable via `ClaudeOptions.WorkingDirectory`. Par défaut : `%TEMP%\forge-sessions\{sessionId}\` (créé à la demande, supprimé après le stream). Ce répertoire est vide à la création — le process n'a accès à aucun fichier applicatif Forge.

**Variables d'environnement** : liste blanche stricte construite explicitement dans `ClaudeProcessRunner` :
- `ANTHROPIC_API_KEY` — obligatoire pour que le CLI s'authentifie
- `PATH` — pour que le CLI puisse résoudre ses propres dépendances
- `HOME` (Linux/Mac) / `USERPROFILE` (Windows) — pour que le CLI accède à `~/.claude/` (skills, config)
- `CLAUDE_CONFIG_DIR` — si la config est à un emplacement non standard (optionnel, configurable)

Toutes les autres variables du process parent (`MARIADB_CONNECTION_STRING`, `JIRA_API_TOKEN`, `ASPNETCORE_*`, `FORGE_*`, etc.) sont **explicitement exclues**.

## Justification

**Le CLI claude peut utiliser des tools bash/filesystem** lors de l'exécution des skills `/forge:*`. Si le working directory est le répertoire de l'API ou du projet, le process enfant peut lire des fichiers sensibles (connection strings, tokens, code source) et potentiellement les exfiltrer dans sa réponse ou via des side effects.

**L'héritage naïf d'environnement est dangereux** : en .NET, `ProcessStartInfo.UseShellExecute = false` + `ProcessStartInfo.Environment.Clear()` puis ajout manuel est le seul moyen de construire un environnement propre. Sans ça, tous les secrets injectés dans l'application (via `appsettings.Production.json`, variables d'environnement Docker, etc.) seraient visibles du process enfant.

**Le répertoire temporaire par session** isole les éventuels fichiers créés par le CLI (certains skills peuvent créer des fichiers temporaires). La suppression post-stream garantit qu'il n'y a pas d'accumulation de données.

**Accès à `~/.claude/`** est nécessaire : c'est là que vivent les skills `/forge:*` qui font l'intérêt du produit. Sans `HOME`/`USERPROFILE`, le CLI ne trouverait pas sa configuration. C'est un accès intentionnel et documenté.

## Alternatives écartées

- **Héritage complet de l'environnement parent** (`ProcessStartInfo.Environment` non modifié) : expose tous les secrets de l'application au process enfant. Inacceptable en production.
- **Working directory = répertoire du projet** : donne au CLI accès aux fichiers source et aux configs. Inacceptable pour les mêmes raisons.
- **Sandbox OS (chroot, namespace Linux)** : niveau d'isolation max, mais sur-ingénierie pour MVP. La liste blanche d'env + répertoire neutre couvre 95% du risque sans complexité opérationnelle.
- **User OS dédié avec permissions restreintes** (run le process enfant sous un user sans droits) : bonne pratique en production, mais configuration OS-dépendante et hors-scope MVP. Candidat V3 (conteneurisation).

## Impact

- **Sur le code** : `ClaudeProcessRunner` construit explicitement `ProcessStartInfo.Environment` (vider puis peupler depuis la liste blanche). `ProcessStartInfo.UseShellExecute = false`. Le répertoire de travail est créé via `Directory.CreateTempSubdirectory` (ou équivalent).
- **Sur le déploiement** : l'utilisateur qui lance le backend doit avoir `ANTHROPIC_API_KEY` dans son environnement. Le répertoire `%TEMP%` doit être accessible en écriture (standard sur tout OS).
- **Sur la sécurité** : réduction de surface d'attaque — en cas de prompt injection réussie dans le contenu Claude, le damage radius est limité au répertoire temp et aux fichiers `~/.claude/`. Les secrets applicatifs (DB, Jira) ne sont pas accessibles.
- **Sur la perf** : création/suppression d'un répertoire temporaire par message — overhead négligeable (< 1 ms).
- **Sur les tests** : `ClaudeProcessRunner` est testé avec un process echo simple qui vérifie que les variables attendues sont bien présentes et que les variables exclues ne le sont pas.

## Suivi

- [ ] Implémenter la suppression du répertoire temporaire dans le bloc `finally` de `ClaudeProcessRunner`
- [ ] Ajouter un test qui vérifie la liste blanche des variables d'environnement transmises
- [ ] Documenter dans le README dev les pré-requis (`ANTHROPIC_API_KEY` dans l'env du développeur)
- [ ] Évaluer si `CLAUDE_CONFIG_DIR` doit pointer vers un répertoire dédié par projet (vs `~/.claude/` partagé) — décision à prendre avec l'utilisateur final avant build
- [ ] En V3 (conteneurisation) : évaluer user dédié sans droits + montage read-only de `~/.claude/`
