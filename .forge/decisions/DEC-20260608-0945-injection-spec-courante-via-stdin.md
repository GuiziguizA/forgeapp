# DEC-20260608-0945 — Injection du SPEC.md courant via stdin (pas via --append-system-prompt)

**Date** : 2026-06-08 09:45
**Contexte** : Sub-build B de la feature "Édition directe". Le system prompt (ADR-013) doit indiquer à Claude qu'il a accès au contenu courant du SPEC.md et son baseSpecHash. Deux options : injecter ces valeurs dynamiques dans `--append-system-prompt` (CLI argument) ou dans le prompt user (stdin).
**Décision** : Injection via stdin uniquement. `--append-system-prompt` reste statique (configuré dans `appsettings.Development.json`, explique le format JSON-ops et le mode édition directe). Le `BuildPrompt` de `ClaudeStreamService` préfixe le prompt envoyé en stdin avec un bloc `[SPEC.MD COURANT ...] baseSpecHash: <hash> ... [FIN SPEC.MD]`.
**Alternatives écartées** :
- **Injection via `--append-system-prompt` dynamique** : nécessiterait de reconstruire l'argument CLI à chaque appel (coûteux) et risque d'introduire des arguments user-controlled dans le CLI (ADR-001 strict : pas d'entrée user en argument CLI).
- **2e fichier temporaire passé en --add-dir** : trop complexe, expose le filesystem du backend.
**Lien** : ADR-013, ADR-001 (no user input in CLI args), ADR-005 (Process.Start sécurisé)
