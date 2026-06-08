# ADR-004 — Cycle de vie du process `claude` : un process par message

**Statut** : Accepté  
**Date** : 2026-06-06

## Contexte

La spec (Q5) pose explicitement la question : un process `claude` par message ? par session (long-lived) ? un pool ? Ce choix impacte directement la latence du premier token et la robustesse du système.

## Décision

Un process `claude` est spawné par message utilisateur et détruit dès la fin du stream (exit normal ou timeout). Il n'y a pas de process long-lived ni de pool en MVP. Le contexte de conversation (messages précédents) est transmis à chaque appel via le prompt construit par l'Application (historique injecté dans le prompt système ou utilisateur).

## Justification

**Isolation et robustesse** : un process par message garantit qu'une erreur, un timeout ou un comportement inattendu du CLI n'impacte qu'un seul message. Un process long-lived qui plante en cours de session oblige à reconstruire l'état, ce qui est complexe et source de bugs.

**Pas de state caché** : le binaire `claude` maintient peut-être un état interne (historique, context window) dans un mode long-lived. On ne peut pas se fier à cet état de façon déterministe pour la persistance — on gère l'historique côté Forge.Application (en reconstruisant le prompt). C'est plus prévisible.

**Alignement avec le pattern sub-agents** (`[[Claude Code - Sub-agents]]`) : chaque invocation de claude est traitée comme une instance isolée avec son propre contexte fourni explicitement — pas d'état partagé entre invocations. Ce pattern est bien documenté et prévisible.

**Estimation de latence** :
- Spawn process Windows (cold start binaire) : 100–300 ms
- Initialisation runtime claude CLI (chargement config, auth check) : 500–2 000 ms (estimation — dépend de la machine et du réseau pour vérifier la clé)
- Premier token généré par Anthropic API : 300–800 ms (network + TTFT API)
- **Latence totale avant premier token : 900 ms–3 100 ms** (médiane estimée ~1 500 ms)

Cette latence est acceptable pour un outil de spécification (vs un chat temps-réel). L'indicateur "chargement en cours..." dans Angular couvre cette période.

**Alternative long-lived rejetée pour MVP** : maintenir un process entre les messages d'une session réduirait la latence de spawn (~300–500 ms gagnés) mais introduit une complexité de gestion d'état, de détection de process mort, et de reconnexion — sur-ingénierie pour un MVP mono-utilisateur.

**Alternative pool rejetée** : un pool aurait du sens si des dizaines de messages sont envoyés simultanément. En mono-utilisateur MVP, un pool de 1 process pré-chaud est équivalent à long-lived (mêmes problèmes) et un pool de N > 1 est du gaspillage.

## Alternatives écartées

- **Process long-lived par session** : complexité de détection de process mort + reconnexion, état interne du CLI non contrôlé, fuite de ressources si la session reste ouverte longtemps sans usage. Bénéfice : -300 ms sur les messages 2+. Coût : complexité disproportionnée.
- **Pool de process pré-chauds** : réduit la latence de spawn mais complexité de pooling (checkout, retour, timeout), inutile en mono-utilisateur MVP. Candidat V2 si la latence est un problème mesuré.
- **Mode long-lived via `--continue-session` ou argument équivalent du CLI** : si le CLI claude expose un mécanisme de continuation de session, cela mérite d'être exploré en V2 — mais ce mécanisme n'est pas documenté de façon stable et créerait un couplage fort à l'implémentation interne du CLI.

## Impact

- **Sur le code** : `ClaudeProcessRunner.RunAsync` est une méthode stateless qui spawn, streame, et détruit le process. L'historique est passé en paramètre (construit par `SendMessageCommandHandler` à partir de `IMessageRepository.GetBySessionId`).
- **Sur le déploiement** : chaque message crée un process OS temporaire. Surveiller le count de processes sur la machine. En MVP mono-utilisateur, max 1 process actif à la fois — pas de problème.
- **Sur la sécurité** : le process est détruit même en cas d'exception (bloc `using` ou `try/finally` sur `Process`). Un timeout configurable (défaut 120 s) tue le process via `Process.Kill()` si la réponse tarde anormalement.
- **Sur la perf** : latence premier token estimée 900 ms–3 100 ms (voir ci-dessus). L'indicateur de chargement Angular doit s'afficher immédiatement à l'envoi du message (avant même la première réponse SSE).
- **Sur les tests** : chaque test qui invoque `IClaudeRunner` reçoit une instance fraîche — pas d'état à nettoyer entre tests.

## Suivi

- [ ] Mesurer la latence réelle de spawn + TTFT sur la machine de dev (benchmark avec `Stopwatch`)
- [ ] Configurer le timeout dans `ClaudeOptions.TimeoutSeconds` (défaut 120 s)
- [ ] S'assurer que `Process.Kill()` est appelé dans le bloc `finally` (pas de zombie process)
- [ ] Explorer si `claude --no-auth-check` (ou équivalent) réduit le cold start en V2
