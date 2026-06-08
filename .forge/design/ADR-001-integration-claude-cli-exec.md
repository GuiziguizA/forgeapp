# ADR-001 — Intégration Claude via CLI exec (Process.Start + stdin/stdout)

**Statut** : Accepté  
**Date** : 2026-06-06

## Contexte

La spec (§5.1) tranche explicitement : le backend C# doit exécuter le binaire `claude` (Claude Code CLI) via `System.Diagnostics.Process` pour générer les réponses. Cette décision a été validée par l'utilisateur (D2 dans SPEC.md). Deux questions restent à trancher dans ce design : le format de sortie à parser et le mode de passage du prompt (argument vs stdin).

## Décision

Le prompt est transmis exclusivement via stdin du process enfant. Le format de sortie cible est `--output-format stream-json` si le CLI claude le supporte au moment du build ; sinon fallback sur texte brut ligne par ligne. Aucun argument CLI dynamique issu de données utilisateur n'est jamais construit.

## Justification

**Passage par stdin uniquement** : passer le prompt en argument `--message "..."` exposerait le contenu utilisateur sur la ligne de commande, visible dans `ps aux` et dans les logs système, et ouvre un vecteur d'injection shell si le prompt contient des caractères spéciaux. Stdin est un flux opaque inaccessible aux outils de monitoring système. C'est la pratique standard pour les intégrations CLIs qui reçoivent du contenu arbitraire.

**`stream-json` vs texte brut** : le format `stream-json` (une ligne JSON par token) est préférable car il sépare proprement les types d'événements (text, tool_use, error, done). Le parser peut router chaque type sans heuristique. En fallback texte brut, chaque ligne lue sur stdout est traitée comme un fragment de token — plus simple mais moins robuste (impossible de distinguer un token d'un message d'erreur ou de statut).

**Pas d'argument dynamique** : toute la sécurité repose sur ce principe. Les arguments sont statiques (fixés dans `ClaudeOptions`, déterminés à la configuration, non modifiables par l'utilisateur). Le seul canal d'entrée variable est stdin, qui est un flux de bytes sans interprétation shell.

## Alternatives écartées

- **Anthropic SDK C# (API directe)** : l'hypothèse H1 et la décision D2 l'excluent explicitement. L'objectif est de préserver l'accès aux skills `/forge:*` existants qui vivent dans la config `~/.claude/`, inaccessible via l'API directe.
- **Arguments `--message` sur la ligne de commande** : risque d'injection, exposition du prompt dans les logs OS, limite de longueur de ligne de commande OS. Écarté pour des raisons de sécurité non négociables.
- **Fichier temporaire comme vecteur de prompt** : ajoute de la complexité (création/suppression fichier, race conditions), sans avantage sur stdin.

## Impact

- **Sur le code** : `ClaudeProcessRunner` gère un `StreamWriter` sur stdin et un `StreamReader` sur stdout. Le parser stdout est isolé dans une classe `ClaudeOutputParser` (interchangeable selon le format).
- **Sur le déploiement** : le binaire `claude` doit être présent dans le PATH du process qui exécute le backend. En développement local : OK (installé sur la machine). En conteneur (V3+) : l'image doit embarquer le binaire — impact Dockerfile à prévoir.
- **Sur la sécurité** : stdin est le seul canal d'entrée variable. Les variables d'environnement du process enfant suivent une liste blanche stricte (voir ADR-005). L'exit code non-zéro est systématiquement traité comme une erreur.
- **Sur la perf** : latence de spawn d'un process .NET sur Windows ≈ 50–200 ms (voir ADR-004 pour l'impact sur le premier token). Cette latence est incompressible.
- **Sur les tests** : `IClaudeRunner` est mockable. Un fake echo-process permet de tester le parsing sans quota Anthropic. Les tests d'intégration contre le vrai binaire sont opt-in (`[Trait("Category", "Integration")]`).

## Suivi

- [ ] Vérifier que `claude --output-format stream-json` est disponible sur la version CLI installée
- [ ] Documenter le format exact des lignes JSON émises par le CLI (type, value, done)
- [ ] Implémenter le fallback texte-brut si `stream-json` n'est pas supporté
- [ ] Vérifier la limite de taille stdin (prompts > 100 KB ?) — tester avec une spec longue
- [ ] Tester le comportement sur exit code non-zéro (quota dépassé, clé API invalide)
