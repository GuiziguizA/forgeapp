# ADR-017 — Design system front : adoption de Tailwind CSS + tokens Material Design 3

**Statut** : Accepté  
**Date** : 2026-06-10  
**Décisions de référence** : ADR-009 (architecture Angular), maquettes Stitch « Forge — Product Spec Pipeline », stack-defaults (« Front : toute déviation tracée en ADR »)

---

## Contexte

Le front `forge-web` (Angular 19, standalone + signals, ADR-009) n'avait **aucun design system** : `styles.css` vide, composants rendus avec des `style="…"` inline minimalistes, pas de bibliothèque UI. Des maquettes ont été fournies (exports Stitch) pour trois vues — Dashboard sessions, détail de session (chat + éditeur SPEC.MD en deux panneaux), thème sombre.

Ces maquettes sont entièrement exprimées en **classes utilitaires Tailwind** avec une configuration de tokens **Material Design 3** (palette sombre, polices Geist / JetBrains Mono, échelle d'espacement et de typographie).

`stack-defaults` n'impose pas de framework CSS pour le front, mais exige que **toute déviation des défauts soit consignée en ADR**. Introduire un framework de styling est une décision structurante → cet ADR.

## Décision

**Adopter Tailwind CSS v3 au build** comme couche de styling du front, avec les tokens des maquettes portés à l'identique.

- `tailwindcss@^3.4` en `devDependency` ; **auto-détecté** par le builder Angular 19 (pipeline PostCSS), aucun `postcss.config` manuel.
- `tailwind.config.js` reprend **verbatim** les tokens des maquettes : `colors` MD3, `borderRadius`, `spacing` (dont `sidebar_width`), `fontFamily` et `fontSize` nommés (`display-lg`, `headline-md`, `body-md`, `code-md`, `label-caps`, `status-badge`…). `darkMode: 'class'`, `content: ['./src/**/*.{html,ts}']` (purge des classes inutilisées).
- `styles.css` : directives `@tailwind`, base sombre (`body` `#050505`), réglage `.material-symbols-outlined`, scrollbar fine `.custom-scrollbar`, animation `.streaming-dots`.
- `index.html` : `class="dark"` sur `<html>` + polices Google (Geist, JetBrains Mono, Material Symbols Outlined).
- **Shell applicatif** : `AppComponent` héberge la sidebar globale 240 px ; les filtres de statut sont des liens `routerLink` vers `/sessions` avec query param `status`, lus par `SessionsListComponent`.
- Les composants existants (`sessions-list`, `session-detail`, `spec-diff-review`) sont restylés en classes utilitaires, **logique et API publiques inchangées**.

**Périmètre données** : les éléments décoratifs des maquettes sans donnée réelle au backend (statistiques chiffrées, avatars propriétaires, recherche globale, profil utilisateur) **ne sont pas reproduits** — seules les vraies données sont câblées (cf. règle « ne jamais inventer une donnée absente »).

## Justification

- **Fidélité & vélocité** : les maquettes *sont* du Tailwind. Réutiliser les classes donne une correspondance pixel quasi directe ; toute autre approche reviendrait à retraduire manuellement des centaines d'utilitaires.
- **Greenfield** : `styles.css` était vide et aucune lib UI n'était présente — aucune migration ni conflit de styles. Le coût d'adoption est minimal.
- **Bundle maîtrisé** (pilier Performance) : Tailwind **au build** purge les classes inutilisées → `styles.css` à 17 kB brut / **3,7 kB** transféré, total initial **84 kB** transféré (budgets `500 kB` / `1 MB` respectés). Le CDN Tailwind est explicitement écarté (cf. ci-dessous).
- **Intégration native** : Angular 19 détecte `tailwind.config.js` et branche PostCSS sans configuration supplémentaire.
- **Cohérence avec ADR-009** : standalone + signals + `OnPush` + nouvelle syntaxe de contrôle (`@if`/`@for`) conservés. Tailwind n'agit que sur la couche présentation.

## Alternatives écartées

- **CSS pur + variables CSS** : aucune dépendance ajoutée, mais traduction manuelle de tout l'utilitaire des maquettes → verbeux, fidélité moindre, effort nettement supérieur, et un budget `anyComponentStyle` (8 kB par composant) vite atteint avec des `styles:` volumineux. Tailwind garde les styles dans la couche globale purgée.
- **Tailwind via CDN** (comme les maquettes) : embarque le moteur JIT côté navigateur → **viole le pilier Performance** (« bundle maîtrisé ») et dépend d'un script tiers au runtime. Écarté au profit du build.
- **Angular Material** : impose son propre design system (Material Components) qui entrerait en conflit avec les tokens MD3 *custom* des maquettes ; plus lourd, moins fidèle. Écarté.

## Impact

**Sur le code** :
- Ajout : `tailwind.config.js`, directives dans `styles.css`, polices + `class="dark"` dans `index.html`.
- `AppComponent` devient le shell (sidebar + `router-outlet`), imports `RouterLink`/`RouterLinkActive`.
- `SessionsListComponent` : restyle dashboard, filtre piloté par query param `status` (injecte `ActivatedRoute`), suppression des éléments factices, ajout du signal `totalCount`.
- `SessionDetailComponent` : passage en layout deux panneaux (chat 40 % / SPEC.MD 60 %) + top bar ; tous les bindings conservés.
- `SpecDiffReviewComponent` : restyle thème sombre (couleurs `accent`/`bg` adaptées), logique de sélection/édition inchangée.

**Sur le déploiement** : une `devDependency` (`tailwindcss`) ; commande de build inchangée (`ng build`). Aucune migration BDD.

**Sur la performance** : styles purgés (3,7 kB transféré), lazy loading par feature conservé.

**Sur les tests** : 20 tests Karma verts (ChromeHeadless). `app.component.spec` corrigé (assertion de titre obsolète « Hello, forge-web » remplacée par le rendu réel + `provideRouter`) ; `sessions-list.spec` complété d'un stub `ActivatedRoute`. Aucune assertion métier dénaturée.

**Sur la sécurité** : pas de surface nouvelle. Les contenus utilisateur restent échappés par l'interpolation Angular. Les polices sont chargées depuis Google Fonts (dépendance réseau au runtime) — fallback `sans-serif` / `monospace` déclaré si indisponible.

## Suivi

- [ ] Envisager l'auto-hébergement des polices (Geist, JetBrains Mono, Material Symbols) pour supprimer la dépendance réseau Google Fonts.
- [x] `spec-versions` et `spec-proposal-card` harmonisés en Tailwind sombre (extension post-revue) — tout le front utilise désormais Tailwind, plus aucun `style=` inline statique résiduel (seuls subsistent des `[style.*]` dynamiques légitimes dans le diff).
- [ ] `spec-proposal-card` n'est **plus référencé** (session-detail utilise `spec-diff-review`) — candidat à suppression (dead code conservé car artefact ADR-014).
- [ ] Si des statistiques réelles deviennent disponibles côté API, réintroduire la grille bento du Dashboard avec des données câblées.
