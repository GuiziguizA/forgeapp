# ADR-003 — Streaming Backend → Frontend via Server-Sent Events (SSE)

**Statut** : Accepté  
**Date** : 2026-06-06

## Contexte

CA3 exige que les tokens Claude soient affichés progressivement dans le frontend Angular. Deux options standard pour le streaming HTTP : Server-Sent Events (SSE) et WebSocket. La spec (H3, Q1) posait la question ouverte — elle est tranchée ici.

## Décision

On utilise Server-Sent Events (SSE) avec `Content-Type: text/event-stream`. Le backend expose un endpoint `GET /api/sessions/{id}/messages/stream?messageId={id}` qui consomme le `IAsyncEnumerable<string>` de `IClaudeRunner` et envoie des événements SSE. Angular utilise l'API native `EventSource`. Le protocole d'événements est :

- `data: <token>\n\n` — fragment de texte pendant le stream
- `event: complete\ndata: {"messageId": <id>}\n\n` — fin du stream, ID du message assistant persisté
- `event: error\ndata: {"message": "<texte actionnable>"}\n\n` — erreur Claude ou timeout

## Justification

**SSE est unidirectionnel serveur → client**, ce qui correspond exactement au besoin : le backend pousse les tokens, le frontend reçoit. Il n'y a pas de communication client → serveur pendant le streaming (le message user est déjà envoyé via POST avant).

**SSE est nativement supporté** par Angular via `EventSource` (API browser standard, pas de lib externe). La gestion de reconnexion automatique est intégrée au protocol SSE (`retry:` field). Les firewalls et proxies HTTP/1.1 le gèrent mieux que WebSocket qui nécessite un upgrade de protocole.

**WebSocket ajoute de la complexité sans bénéfice pour ce cas** : protocole bidirectionnel non nécessaire ici, handshake plus complexe, nécessite une lib Angular (ou gestion manuelle), état de connexion plus difficile à déboguer.

**ASP.NET Core** supporte nativement le SSE via `Response.WriteAsync` en boucle avec `IAsyncEnumerable<string>`. Le pattern est simple et testé.

**Comparaison perf** : SSE vs WebSocket ont une latence réseau comparable pour ce cas d'usage. La différence est négligeable (< 1 ms d'overhead de protocole).

## Alternatives écartées

- **WebSocket** : bidirectionnel non nécessaire, protocole plus complexe, upgrade HTTP non supporté par tous les proxies en entreprise, ajout de dépendance Angular. Bénéfice nul pour un streaming unidirectionnel.
- **Long polling** : latence accrue (un aller-retour par fragment), charge serveur plus élevée, UX dégradée. Hors de question pour un streaming de tokens.
- **Chunked transfer encoding (HTTP streaming sans EventSource)** : possible mais non standardisé côté client Angular, parsing manuel du buffer, pas de reconnexion automatique.

## Impact

- **Sur le code** : `MessagesController.Stream` retourne `IActionResult` avec `Response.ContentType = "text/event-stream"` et écrit en boucle avec `Response.WriteAsync`. Un middleware gère les headers CORS pour SSE. Angular : service `ClaudeStreamService` wrappant `EventSource`.
- **Sur le déploiement** : les reverse proxies (Nginx, IIS) doivent être configurés pour désactiver le buffering de réponse sur l'endpoint SSE (`X-Accel-Buffering: no` pour Nginx). À documenter dans le README deploy.
- **Sur la sécurité** : le `messageId` dans le query string est validé (entier > 0, appartient à la session). Pas de fuite de données inter-sessions.
- **Sur la perf** : connexions longues maintenues pendant la durée de génération Claude (potentiellement 30–120 s). Limiter le nombre de sessions simultanées (MVP mono-utilisateur : pas de contrainte en pratique).
- **Sur les tests** : le fake `IClaudeRunner` rejoue un flux de tokens pré-défini — permet de tester le format SSE sans binaire claude.

## Suivi

- [ ] Configurer le middleware CORS pour autoriser SSE depuis l'origine Angular dev (localhost:4200)
- [ ] Documenter la configuration Nginx / reverse proxy (disable buffering)
- [ ] Vérifier que `EventSource` Angular gère correctement la reconnexion (ne pas re-streamer le même message)
- [ ] Ajouter un event `heartbeat` toutes les 15 s pour maintenir la connexion ouverte si le LLM est lent au démarrage
