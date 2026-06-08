# ADR-014 — UI inline `<spec-proposal-card>`

**Statut** : Accepté  
**Date** : 2026-06-08  
**Décisions de référence** : D3 (diff inline dans le chat), D4 (multi-opérations autorisées), D5 (accept silencieux), RG2 (diff visible), RG3 (no auto-apply), RG5 (édition du diff)

---

## Contexte

D3 décide que le diff apparaît inline dans le fil de conversation, sous forme d'un type spécial de message assistant. L'UI doit permettre Accept / Reject / Edit (RG5) sur chaque proposition. La feature doit coexister avec les boutons MVP "→ Spec (remplacer/ajouter)" existants qui restent utiles pour les questions de cadrage (CA5).

---

## Décision

### Composant `SpecProposalCardComponent`

Composant Angular standalone (`selector: app-spec-proposal-card`). Injecté dans `SessionDetailComponent` au sein du fil de messages, sous le contenu textuel du message assistant correspondant.

**Inputs** :
- `proposal` : `SpecProposalViewModel` (id, status, operationsJson, editedByUser, sessionId)
- `disabled` : boolean — true si session n'est plus en Draft (RG7, CA6)

**Outputs** :
- `accepted` : `EventEmitter<{ proposalId: number, editedOperationsJson?: string }>` 
- `rejected` : `EventEmitter<{ proposalId: number }>`

**Signal interne** :
- `mode` : `signal<'compact' | 'expanded' | 'editable'>` — défaut 'compact'
- `editedJson` : `signal<string>` — contenu de la textarea en mode Editable
- `parseError` : `signal<string | null>` — erreur de parse JSON si l'utilisateur entre un JSON invalide
- `localStatus` : `signal<'pending' | 'accepted' | 'rejected' | 'conflict' | 'error'>` — état de la carte, synchronisé depuis `proposal.status`

### Mode Compact (défaut)

Affiche la liste des opérations sous forme de **badges colorés** basés sur le `op` :
- `add_section` : badge fond vert `+ Section : <name>`
- `replace_section` : badge fond orange `~ Section : <name>`
- `append_to_section` : badge fond vert clair `+ Dans : <name>`
- `update_item` : badge fond orange `~ <id>` (ex : `~ RG7`)
- `delete_item` : badge fond rouge `- <id>` (ex : `- CA3`)

Les badges sont parsés depuis le JSON de `proposal.operationsJson` (pas de parsing Markdown côté Angular).

Boutons visibles (si status=Pending et non disabled) :
- **Accepter** — déclenche `accepted.emit({ proposalId })`
- **Rejeter** — déclenche `rejected.emit({ proposalId })`
- Lien texte "Voir le détail" → bascule en mode Expanded
- Lien texte "Éditer le JSON" → bascule en mode Editable

### Mode Expanded

Affiche pour chaque opération :
- Le badge de type (comme en Compact)
- En dessous : le `content` textuel en police monospace, scrollable verticalement (max-height: 200px par opération)
- Pour `delete_item` : texte grisé "Cet item sera supprimé"

Boutons identiques à Compact + lien "Réduire".

### Mode Editable

Textarea pleine largeur pré-remplie avec le tableau `operations` (le champ `baseSpecHash` est omis — Claude l'a calculé, l'utilisateur ne devrait pas le modifier) :

```json
[
  {"op": "append_to_section", "name": "Règles métier", "content": "- **RG8** — ..."},
  {"op": "append_to_section", "name": "Critères d'acceptation", "content": "- **CA8** — ..."}
]
```

Validation côté Angular (légère — pas de JSON Schema complet) : à chaque modification, tenter `JSON.parse()`. Si invalide → afficher `parseError` "JSON invalide : <message>". Bouton "Accepter le JSON modifié" reste désactivé si JSON invalide.

À l'accept en mode Editable : le frontend reconstruit le JSON complet `{ "baseSpecHash": "<original>", "operations": <editedArray> }` et le passe dans `accepted.emit({ proposalId, editedOperationsJson: jsonComplet })`.

### États de la carte

| Status | Fond | Contenu | Boutons |
|--------|------|---------|---------|
| pending | blanc / border gris | badges + boutons | Accepter / Rejeter / Détail / Éditer |
| accepted | fond vert pâle | "Appliqué" + badges en grisé | Aucun |
| accepted + editedByUser | fond vert pâle | "Appliqué (édité)" + badge "édité" | Aucun |
| rejected | fond gris | "Rejeté" + badges en grisé | Aucun |
| conflict | fond rouge pâle | Message "La spec a changé manuellement..." | Bouton "Redemander à Claude" |
| error | fond orange pâle | Message d'erreur (422) | Bouton "Éditer le JSON" |

**État conflict** : affiché quand le backend répond 409. Le bouton "Redemander à Claude" prépare dans la textarea message : "La spec a changé depuis ta dernière proposition. Peux-tu regénérer un diff basé sur la version courante ?" — l'utilisateur peut l'envoyer en un clic.

**État error** : affiché quand le backend répond 422 (ops invalides, section introuvable...). Le bouton "Éditer le JSON" bascule directement en mode Editable.

### Intégration dans `SessionDetailComponent`

Nouveau signal `proposalMap` : `signal<Map<number, SpecProposalViewModel>>(new Map())`.

Au chargement de la page (CA7) : appel `GET /api/sessions/{id}/proposals` → reconstruit la map `<assistantMessageId, SpecProposal>`.

À la réception d'un SSE `event:proposal` : insère dans la map.

Dans le template du fil de messages :
```
@for (msg of messages(); track msg.id) {
  <!-- message ordinaire -->
  @if (proposalMap().has(msg.id)) {
    <app-spec-proposal-card
      [proposal]="proposalMap().get(msg.id)!"
      [disabled]="session()!.status !== 'Draft'"
      (accepted)="onAccept($event)"
      (rejected)="onReject($event)" />
  }
}
```

Les boutons MVP "→ Spec (remplacer/ajouter)" sur les messages texte ordinaires restent présents et fonctionnels. Ils ne sont pas affichés si `proposalMap().has(msg.id)` (un message qui est une proposition ne propose pas aussi les boutons manuels — la carte remplace l'interaction).

### Endpoint `GET /api/sessions/{id}/proposals`

Nouveau endpoint dans `SpecProposalsController`. Retourne la liste des propositions de la session ordonnées par `CreatedAt DESC`, avec leur `AssistantMessageId`. Utilisé au chargement pour reconstituer `proposalMap`.

---

## Justification

**Inline vs panneau latéral** : D3 tranche. L'inline est plus naturel dans un paradigme conversationnel — la proposition est une réponse dans le fil, pas un document séparé.

**3 modes (Compact / Expanded / Editable)** : divulgation progressive. L'utilisateur voit d'abord un résumé (Compact), peut approfondir (Expanded) avant d'accepter, et peut modifier si Claude s'est trompé dans les détails (Editable, RG5). Mode Compact par défaut pour ne pas surcharger l'interface pour les propositions simples (1-2 ops).

**Parse JSON côté Angular pour les badges** : le frontend ne reçoit que `operationsJson` (chaîne). Il doit parser pour afficher les badges. `JSON.parse` est natif, pas de librairie requise. Erreur de parse → affichage de la chaîne brute. Cas théoriquement impossible (le backend n'émet pas `event:proposal` sur JSON invalide) mais défense en profondeur.

**`baseSpecHash` omis de la textarea Editable** : valeur technique opaque pour l'utilisateur. La passer dans la textarea invite à l'erreur de modification. Le frontend la conserve en mémoire et la réinjecte à l'accept.

**Accept silencieux** (D5) : pas de modal de confirmation. La carte est visuellement claire (badges couleur) et l'utilisateur peut consulter le mode Expanded avant d'accepter. Le risque d'accept accidentel est atténué par la disposition visuelle.

---

## Alternatives écartées

- **Modal de confirmation avant accept** : friction excessive, rejeté par D5.
- **Panneau latéral "diff viewer"** : rejeté par D3. Reporté en V2.
- **Rendu diff HTML (rouge/vert ligne par ligne)** : nécessiterait un parser Markdown complet côté Angular. Complexité disproportionnée pour MVP — les badges par opération suffisent pour la lisibilité. Reporté en V2.
- **Retirer les boutons MVP "→ Spec"** : ces boutons restent utiles pour les questions de cadrage. Les retirer casserait le flow des utilisateurs qui posent des questions à Claude et veulent intégrer la réponse textuellement. Conservés.
- **Angular Material / PrimeNG pour la carte** : surcharge de dépendance pour un composant spécifique. Styles inline ou CSS minimal suffisent pour MVP (cohérent avec le style actuel de `SessionDetailComponent`).

---

## Impact

**Sur le code** :
- Forge.Web : nouveau composant `SpecProposalCardComponent` (standalone, sans dépendance externe UI)
- `SessionDetailComponent` : `proposalMap` signal, `onAccept`, `onReject` méthodes, appel `GET /proposals` au `ngOnInit`, traitement SSE event:proposal dans `streamPollHandle`
- Nouveau service `SpecProposalsApiService` dans `core/services/` pour les appels `POST /proposals/{id}/accept` et `POST /proposals/{id}/reject` et `GET /sessions/{id}/proposals`
- Nouveau modèle `SpecProposalViewModel` dans `core/models/`

**Sur la sécurité** : le `operationsJson` est affiché en texte brut (non rendu en HTML). Aucun `innerHTML`. Pas de risque XSS.

**Sur la performance** : `proposalMap` est une Map (O(1) lookup). La reconstitution au chargement est une requête unique `GET /proposals` (pas de N+1 queries). Taille des données : quelques Ko par proposition, pagination non requise pour MVP.

**Sur les tests** :
- Tests unitaires `SpecProposalCardComponent` (Jest + Angular Testing Library) : rendu en mode Compact/Expanded/Editable, émission des événements accept/reject, état conflict/error, disabled=true bloque les boutons
- Tests E2E (Playwright) : flux complet "envoyer message → propositioncard affichée → cliquer Accept → spec textarea mise à jour"
