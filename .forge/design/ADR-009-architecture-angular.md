# ADR-009 — Architecture Angular v20 : standalone components, signals, structure feature

**Statut** : Accepté  
**Date** : 2026-06-06

## Contexte

La spec (H2) fixe Angular v20+ avec signals. Le découpage des modules, la gestion d'état et la stratégie de routing ne sont pas précisés. Ce sont des décisions structurantes pour le frontend.

## Décision

**Standalone components** partout : aucun `NgModule` sauf le bootstrapping. Chaque composant, directive et pipe est `standalone: true`. Le routing utilise `provideRouter` avec lazy loading par feature.

**Signals pour la gestion d'état locale et partagée** : `signal()` et `computed()` pour l'état local des composants. `effect()` pour les side effects. Pas de NgRx ni de BehaviorSubject pour le MVP — les services avec `signal()` couvrent le besoin.

**Structure feature-first** :
```
src/app/
  features/
    sessions/          # liste, création, transitions d'état
    conversation/      # fil de messages, SSE streaming, édition spec
    spec-versions/     # liste et lecture des versions
    export/            # export Jira, feedback
  shared/
    ui/                # composants génériques (button, card, badge)
    services/          # ApiService (HttpClient wrapper), StreamService (EventSource)
    models/            # interfaces TypeScript (Session, Message, SpecVersion)
    utils/             # pipes, helpers
  core/
    interceptors/      # error handler HTTP global
    providers/         # configuration DI root
```

**Routing** : routes lazy chargées par feature (`loadComponent`). Route racine `/` → liste sessions. Route `/sessions/:id` → conversation + versions. Route `/sessions/:id/export` → export.

**HttpClient** : `provideHttpClient(withFetch())` (Angular 17+). Pas de module HTTP. Les services features consomment `HttpClient` directement (pas de service générique surchargé).

**SSE / EventSource** : service `ClaudeStreamService` dans `shared/services/` qui wrape `EventSource`. Retourne un `Observable<string>` (tokens) + `Observable<{messageId: number}>` (complete) + `Observable<string>` (error). Le composant `ConversationComponent` souscrit et met à jour un signal `streamingContent = signal('')`.

## Justification

**Standalone components** sont le standard Angular v17+ — pas de raison de créer des NgModules pour un nouveau projet. Réduit le boilerplate, améliore le tree-shaking.

**Signals vs NgRx** : NgRx est justifié pour des flux complexes avec effets asynchrones nombreux et partagés entre features. Pour Forge MVP (mono-utilisateur, 4 features simples), les signals + services partagent l'état nécessaire (session courante, statut streaming) sans la verbosité NgRx. La migration vers NgRx Signal Store est possible en V3 si la complexité augmente.

**Feature-first vs layer-first** : le découpage par feature (sessions/, conversation/) est plus cohérent avec la navigation utilisateur et facilite le lazy loading. Layer-first (components/, services/, models/) devient illisible quand les features grandissent.

**Pas de state management externe** : `SessionStore = { sessions: signal([]), currentSession: signal(null), isLoading: signal(false) }` dans un service `SessionStateService` injectable en root. Simple, testable, sufficient pour MVP.

## Alternatives écartées

- **NgRx (avec ou sans Signal Store)** : sur-ingénierie pour 4 features MVP. Ajoute 200+ lignes de boilerplate (actions, reducers, effects, selectors) pour un bénéfice limité en mono-utilisateur. Candidat V3 si l'état devient complexe.
- **NgModules** : pattern déprécié de facto depuis Angular 17. N'apporte rien qu'on ne puisse faire avec standalone + providedIn.
- **RxJS BehaviorSubject pour l'état** : verbeux, gestion des subscriptions manuelle, plus difficile à déboguer que les signals. Les signals sont plus idiomatiques en Angular v20.
- **Micro-frontends** : hors de question pour MVP.

## Impact

- **Sur le code** : tous les composants ont `standalone: true`, `changeDetection: ChangeDetectionStrategy.OnPush`. Les templates utilisent la nouvelle syntaxe de contrôle (`@if`, `@for`, `@switch`). Les inputs utilisent les signal inputs (`input()`, `output()`).
- **Sur le déploiement** : Angular CLI build standard (`ng build --configuration production`). Les assets statiques sont servis par l'API ASP.NET Core en production (ou un serveur statique séparé en V3).
- **Sur la sécurité** : `DomSanitizer` utilisé pour le rendu Markdown (si une lib comme `marked` est utilisée). Les contenus utilisateur (titres de session, messages) sont échappés par Angular par défaut (`{{ }}`).
- **Sur la perf** : lazy loading par feature + `OnPush` change detection. Le composant de streaming accumule les tokens dans un signal — la zone Angular est bypassed via `ngZone.runOutsideAngular` pour les événements SSE haute fréquence.
- **Sur les tests** : Jest + Angular Testing Library pour les tests unitaires composants. Playwright pour les tests E2E.

## Suivi

- [ ] Choisir la lib de rendu Markdown (ngx-markdown ou marked.js via DomSanitizer)
- [ ] Décider si Angular est servi par l'API ASP.NET Core (wwwroot) ou par un process séparé (Node/Nginx)
- [ ] Configurer le proxy Angular dev (`proxy.conf.json`) pour rediriger `/api/` vers `localhost:5000`
- [ ] Valider la gestion du signal `streamingContent` avec `OnPush` — s'assurer que la vue se met à jour token par token sans dégrader les perfs
