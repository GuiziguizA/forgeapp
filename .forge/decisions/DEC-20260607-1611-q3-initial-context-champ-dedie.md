# DEC-20260607-1611 — Q3 : Contenu initial d'une session — champ dédié InitialContext

**Date** : 2026-06-07 16:11
**Contexte** : La spec §2 et Q3 mentionnent un "contexte initial saisi à la création" sans préciser comment le stocker. Deux options : (a) champ dédié `InitialContext` sur `Session`, ou (b) premier message `user` dans la table `messages`.

**Décision** : Champ dédié `InitialContext` (string nullable, max 4000 chars) sur l'entité `Session`.

**Justification** :
- Le contexte initial est une **métadonnée de la session** (saisi à la création, ne change plus), pas un tour de parole de l'utilisateur dans la conversation.
- Le stocker comme message `user` briserait le contrat de `Message.Create` (qui requiert un `sessionId` existant et un `sequenceIndex`) et mélangerait des concepts distincts : le contexte système et les échanges conversationnels.
- Un champ dédié est directement exposé dans `SessionDto`, visible depuis la liste des sessions, et peut être injecté dans le prompt système de `ClaudeRunner` sans parser l'historique des messages.
- La table `messages` reste append-only (RG4) et ne contient que des échanges utilisateur/assistant réels.

**Périmètre de cette décision** :
- `InitialContext` est stocké et exposé dans l'API.
- L'injection dans le prompt système lors du premier appel à `ClaudeRunner` est hors scope MVP (TODO dans `ClaudeStreamService` / `SendMessageCommand`).

**Lien** : Q3 spec, migration `AddSessionInitialContext`, `CreateSessionCommand`
