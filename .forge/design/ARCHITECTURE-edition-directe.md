# ARCHITECTURE — Édition directe de la spec par Claude depuis le chat

**Version** : 1.0  
**Date** : 2026-06-08  
**Statut** : Gate humain — en attente de validation avant /forge:build  
**Source de vérité** : `.forge/spec/SPEC-edition-directe.md` (8 CA, 8 RG, 6 décisions D1-D6)  
**Document de référence** : `.forge/design/ARCHITECTURE.md` (MVP initial — amende et étend)

---

## 1. Vue d'ensemble

La feature "Édition directe" transforme le flux conversationnel de Forge : Claude ne produit plus seulement du texte à recopier manuellement, il propose des opérations structurées (JSON-ops) applicables directement sur le SPEC.md courant. Chaque proposition est une entité `SpecProposal` en base, portant un `baseSpecHash` pour la concurrence optimiste. Le frontend affiche la proposition inline dans le fil de conversation sous forme de carte diff accepter/rejeter/éditer. Aucune modification du SPEC.md n'est automatique — l'utilisateur décide à chaque tour (RG3). Le versioning manuel existant est conservé tel quel (D1, ADR-006).

```
 ┌─────────────────────────────────────────────────────────────────────────────┐
 │                        NAVIGATEUR (Angular v20)                             │
 │  SessionDetailComponent  [MODIFIÉ]                                          │
 │    ├── fil de messages (existant)                                           │
 │    │     └── <spec-proposal-card> [NOUVEAU] — inline dans le fil assistant  │
 │    │           Boutons : Accept / Reject / Edit · affiche diff sémantique   │
 │    ├── textarea spec (existant) + compteur "N diffs depuis version" [AJOUT] │
 │    └── requêtes REST + SSE existantes + 2 nouveaux endpoints [AJOUT]        │
 │                          ↕ REST + SSE                                       │
 └─────────────────────────┬───────────────────────────────────────────────────┘
                           │ HTTP/1.1
 ┌─────────────────────────▼───────────────────────────────────────────────────┐
 │                    Forge.Api  (.NET 8, ASP.NET Core)                        │
 │   MessagesController [MODIFIÉ — SSE envoie event "proposal" en plus]        │
 │   SpecProposalsController [NOUVEAU] — accept / reject                       │
 │              ↕ MediatR (CQRS)                                               │
 │   ┌───────────────────────────────────────────────────────────────────┐     │
 │   │              Forge.Application  [MODIFIÉ + NOUVEAU]               │     │
 │   │  Commands nouveaux : ApplySpecProposalCommand                     │     │
 │   │                      RejectSpecProposalCommand                    │     │
 │   │  Service nouveau   : SpecOperationApplier                         │     │
 │   │  Interface nouvelle: ISpecProposalRepository                      │     │
 │   │  Service modifié   : ClaudeStreamService (détection JSON-ops)     │     │
 │   └──────────────┬────────────────────────────┬────────────────────────┘    │
 │                  │                            │                             │
 │   ┌──────────────▼──────┐   ┌────────────────▼────────────────────────┐    │
 │   │  Forge.Domain [+]   │   │  Forge.Infrastructure [+]               │    │
 │   │  SpecProposal [NEW] │   │  SpecProposalRepository [NEW]           │    │
 │   │  ProposalStatus[NEW]│   │  table spec_proposals (migration)       │    │
 │   │  SpecOp value obj   │   │  ClaudeOptions.AppendSystemPrompt [MOD] │    │
 │   └──────────────────────┘   └─────────────────────────────────────────┘   │
 └─────────────────────────────────────────────────────────────────────────────┘
         │ Process.Start (stdin/stdout)
 ┌───────▼──────────────────────┐
 │  claude CLI (binaire)        │
 │  --append-system-prompt [MOD]│
 │  (schéma JSON-ops ajouté)    │
 └──────────────────────────────┘
         │ stdout streaming
 ┌───────▼──────────────┐
 │  MariaDB              │
 │  (+ table             │
 │   spec_proposals)     │
 └───────────────────────┘
```

---

## 2. Découpage — projets et couches touchés

| Projet | Statut | Ce qui change |
|--------|--------|---------------|
| `Forge.Domain` | Modifié | Ajout entité `SpecProposal`, enum `ProposalStatus`, value object `SpecOperation` |
| `Forge.Application` | Modifié + Nouveau | `ClaudeStreamService` modifié. Ajout `ApplySpecProposalCommand`, `RejectSpecProposalCommand`, `SpecOperationApplier`, `ISpecProposalRepository` |
| `Forge.Infrastructure` | Nouveau | `SpecProposalRepository`, migration `AddSpecProposals`, configuration EF `SpecProposalConfiguration` |
| `Forge.Api` | Modifié + Nouveau | `MessagesController` émet un SSE event `proposal`. Nouveau `SpecProposalsController` |
| `forge-web` | Modifié + Nouveau | `SessionDetailComponent` amende son fil de messages. Nouveau composant standalone `SpecProposalCardComponent` |

Couches **non touchées** : `JiraMcpClient`, `JiraExport`, `SpecVersionRepository`, `SessionsController`, `SpecVersionsController`, `ExportController`, toute la logique d'export Jira. La feature est additive.

---

## 3. Composants nouveaux

### 3.1 Entité `SpecProposal` (Domain)

Entité racine. Représente une proposition de modification structurée générée par Claude lors d'un tour de conversation.

**Propriétés** :
- `Id` : int, PK auto-incrémentée
- `SessionId` : int, FK vers `sessions`, NOT NULL
- `AssistantMessageId` : int, FK vers `messages` (role=Assistant), NOT NULL — lie la proposition au message SSE qui l'a produite
- `BaseSpecHash` : string (64 chars, SHA-256 hex), NOT NULL — hash du spec content au moment de la génération
- `OperationsJson` : string (LONGTEXT), NOT NULL — JSON brut des opérations telles que générées par Claude
- `Status` : `ProposalStatus` enum {Pending, Accepted, Rejected}, NOT NULL, DEFAULT Pending
- `EditedByUser` : bool, NOT NULL, DEFAULT false — true si l'utilisateur a modifié les ops avant accept (CA4)
- `CreatedAt` : DateTime UTC, NOT NULL
- `AppliedAt` : DateTime UTC, nullable — renseigné à l'accept

**Règles domaine encodées** :
- `SpecProposal.Create(sessionId, messageId, baseSpecHash, operationsJson)` : constructeur factory, valide que les champs obligatoires ne sont pas vides
- `Accept(editedOperationsJson? = null)` : transition Pending → Accepted, met à jour `AppliedAt`, positionne `EditedByUser = true` si `editedOperationsJson != null`
- `Reject()` : transition Pending → Rejected
- Toute tentative de transition depuis un statut terminal lève `DomainException`

### 3.2 Enum `ProposalStatus` (Domain)

```
Pending   — proposition en attente de décision utilisateur
Accepted  — appliquée au SPEC.md
Rejected  — rejetée, trace conservée
```

### 3.3 Value object `SpecOperation` (Domain)

Représentation typée d'une opération unitaire du JSON-ops. Utilisé par `SpecOperationApplier` pour éviter de manipuler du JSON brut dans la couche Application.

Champs : `Op` (string : add_section / replace_section / append_to_section / update_item / delete_item), `Name` (string?, section cible), `Section` (string?, pour update_item/delete_item), `Id` (string?, identifiant item), `Content` (string?, nouveau contenu), `Position` (string?, pour add_section : "after:NomSection").

### 3.4 Handler `ApplySpecProposalCommand` (Application)

**Command** : `ApplySpecProposalCommand(int SessionId, int ProposalId, string CurrentSpecContent, string? EditedOperationsJson)`

**Handler** :
1. Charge `SpecProposal` via `ISpecProposalRepository.GetByIdAsync`
2. Guard : vérifie que `proposal.Status == Pending`
3. Guard RG7 : vérifie que `session.Status == Draft` (les sessions Validated/Archived ne peuvent plus recevoir de propositions — cf. ADR-016)
4. Guard D2 : calcule `SHA256(CurrentSpecContent)` et compare à `proposal.BaseSpecHash`. Si différent → lève `SpecConflictException` avec message "La spec a changé manuellement depuis cette proposition."
5. Détermine le JSON des opérations à appliquer : `EditedOperationsJson ?? proposal.OperationsJson`
6. Appelle `SpecOperationApplier.Apply(CurrentSpecContent, operationsJson)` → retourne le nouveau contenu spec
7. Appelle `proposal.Accept(EditedOperationsJson)` sur l'entité
8. Persist via `ISpecProposalRepository.UpdateAsync`
9. Retourne `ApplySpecProposalResult { NewSpecContent: string, ProposalId: int }`

Le nouveau contenu spec est retourné au frontend — **c'est le frontend qui met à jour sa textarea** (H1). Aucune persistence de `SpecVersion` ici (D1).

### 3.5 Handler `RejectSpecProposalCommand` (Application)

**Command** : `RejectSpecProposalCommand(int SessionId, int ProposalId)`

**Handler** :
1. Charge `SpecProposal`
2. Guard : `proposal.Status == Pending`
3. Appelle `proposal.Reject()`
4. Persist via `ISpecProposalRepository.UpdateAsync`
5. Retourne `RejectSpecProposalResult { ProposalId: int }`

### 3.6 Service `SpecOperationApplier` (Application)

Service pur (pas d'injection d'infrastructure). Prend un Markdown string et un JSON-ops string, retourne le Markdown modifié. Voir section 8 (Algorithme) et ADR-015.

### 3.7 Interface `ISpecProposalRepository` (Application)

```
AddAsync(SpecProposal proposal, CancellationToken ct) : Task<SpecProposal>
GetByIdAsync(int id, CancellationToken ct) : Task<SpecProposal?>
GetBySessionIdAsync(int sessionId, CancellationToken ct) : Task<IReadOnlyList<SpecProposal>>
UpdateAsync(SpecProposal proposal, CancellationToken ct) : Task
```

### 3.8 `SpecProposalRepository` (Infrastructure)

Implémentation EF Core de `ISpecProposalRepository`. Configuration `SpecProposalConfiguration` avec FK explicites (pattern [[EF Core Pomelo MariaDB conventions]] — piège 1 : FK absentes si non déclarées). Respect du piège `DeleteBehavior.Restrict`.

### 3.9 Composant Angular `<spec-proposal-card>` (Web)

Composant standalone `SpecProposalCardComponent`. Inline dans le fil de conversation, affiché uniquement quand le message assistant contient une proposition (détecté via le signal `proposalMap`).

**Inputs** :
- `proposal` : `SpecProposal` (id, status, operationsJson, editedByUser, baseSpecHash)

**Outputs** :
- `accept` : EventEmitter — déclenche `ApplySpecProposalCommand` avec le JSON courant (original ou édité)
- `reject` : EventEmitter — déclenche `RejectSpecProposalCommand`

**3 modes d'affichage** :
- **Compact** (défaut) : liste des opérations sous forme de badges colorés (+vert / ~orange / −rouge) avec le nom de la section et l'id de l'item si applicable. Boutons Accept / Reject visibles.
- **Expanded** : affiche pour chaque opération le contenu textuel complet (nouveau contenu pour add/replace/append/update, mention "supprimé" pour delete). Scrollable.
- **Editable** : textarea JSON brut pré-rempli avec `operationsJson` — l'utilisateur modifie le JSON directement. Bouton "Accepter le JSON modifié" envoie l'`EditedOperationsJson`. Si le JSON édité est invalide, affichage d'une erreur de parse inline sans bloquer.

**États** :
- `pending` : boutons actifs
- `accepted` : fond vert, message "Appliqué", boutons masqués
- `rejected` : fond gris, message "Rejeté", boutons masqués
- `conflict` : fond rouge, message "La spec a changé manuellement depuis cette proposition", bouton "Redemander à Claude" (efface la proposition, prépare un message de relance)

---

## 4. Composants modifiés

### 4.1 `ClaudeStreamService` (Application)

**Ce qui change** : après accumulation complète du stream, avant de persister le message assistant, le service analyse la réponse accumulée pour détecter une proposition JSON-ops.

**Signature modifiée** : le service reçoit en plus `string currentSpecContent` (contenu courant du SPEC.md, passé par le handler `SendMessageCommand` qui l'a lui-même reçu du frontend via la command).

**Logique de détection** (voir ADR-013 pour la spec complète) :
1. Trim la chaîne accumulée
2. Test `StartsWith("{")` : si non → message texte ordinaire, flux existant inchangé
3. Si oui → tentative `JsonDocument.Parse(trimmed)` avec timeout 500ms
4. Si parse échoue → fallback : traite comme texte, SSE émet event `token` ordinaire (pas de blocage)
5. Si parse OK et possède clé `"operations"` → c'est une proposition
6. Calcule `SHA256(currentSpecContent)` → `baseSpecHash`
7. Persiste `SpecProposal` via `ISpecProposalRepository.AddAsync`
8. Émet un SSE event `proposal` avec payload `{ proposalId, operationsJson, baseSpecHash }` au lieu de l'event `complete` standard (ou en complément — voir ADR-013)

**Compatibilité MVP** : si la réponse n'est pas JSON-ops (question de cadrage, CA5), le flux existant est rigoureusement identique. Aucun changement observable côté frontend pour les messages texte ordinaires.

### 4.2 `ClaudeProcessRunner` / `ClaudeOptions.AppendSystemPrompt` (Infrastructure)

**Ce qui change** : `AppendSystemPrompt` est étendu avec le schéma JSON-ops complet et les instructions de décision question vs proposition.

Le contenu actuel ("Tu es l'assistant produit...") est conservé en préambule. Le complément ajoute :
- Les 5 opérations possibles avec exemples
- La règle RG1 : "soit une question, soit un JSON-ops — jamais les deux"
- La convention de format : si tu proposes une modification, commence ta réponse par `{` et ne produis rien d'autre que le JSON
- Le schéma formel (voir section 7)
- L'instruction explicite de lire le contenu du SPEC.md injecté en contexte avant toute proposition

Voir ADR-013 pour la spec complète du system prompt étendu et le coût en tokens (~500 tokens supplémentaires).

### 4.3 Entité `Session` — gestion du statut frozen (RG7)

**Décision** : réutiliser `SessionStatus.Validated` comme équivalent de "frozen". Voir ADR-016 pour la justification complète.

Le guard existant dans `MessagesController` (`session.Status !== 'Draft'` désactive l'envoi de message) couvre déjà RG7 sans modification. L'`ApplySpecProposalCommand` ajoute le même guard côté backend.

**Pas de nouveau champ ni nouvelle valeur d'enum** `SessionStatus` pour cette feature.

### 4.4 `SessionDetailComponent` (Web)

**Ce qui change** :

1. **Signal `proposalMap`** : `Map<number, SpecProposal>` indexé par `AssistantMessageId`. Alimenté par le SSE event `proposal`.

2. **Rendu du fil de messages** : dans la boucle `@for (msg of messages())`, si `proposalMap().has(msg.id)` → affiche `<app-spec-proposal-card [proposal]="proposalMap().get(msg.id)!" (accept)="onAccept($event)" (reject)="onReject($event)">` sous le contenu textuel du message (ou à la place si le message assistant est entièrement JSON-ops).

3. **Méthode `onAccept(proposalId: number, editedOps?: string)`** : appelle `POST /api/sessions/{id}/proposals/{proposalId}/accept` avec body `{ currentSpecContent, editedOperationsJson? }`. En cas de succès, met à jour `specContent` signal avec `result.newSpecContent`. En cas de conflit (409) → `specProposalCard.status = 'conflict'`.

4. **Méthode `onReject(proposalId: number)`** : appelle `POST /api/sessions/{id}/proposals/{proposalId}/reject`. Met à jour le statut de la carte.

5. **Compteur "N diffs depuis dernière version"** (D1 nuance UX) : signal `acceptedSinceLastVersion` incrémenté à chaque accept. Affiché sous le bouton "Sauvegarder la spec" sous la forme "N modifications acceptées depuis la dernière version".

6. **Gestion du `baseSpecHash`** : la méthode `onAccept` passe `specContent` (la valeur courante de la textarea, pas un snapshot), le backend recalcule le hash et compare à `proposal.BaseSpecHash`.

7. **Compat MVP** : les boutons "→ Spec (remplacer)" et "→ Spec (ajouter)" sur les messages texte ordinaires sont **conservés** (voir note ci-dessous). Ils restent utiles pour les messages question de Claude qui contiennent du Markdown inline utile.

**Note compat MVP** : les boutons "→ Spec (remplacer/ajouter)" ne sont pas retirés dans cette feature. Ils sont conservés et rendent service pour les questions de cadrage (CA5) où Claude peut inclure un exemple Markdown dans sa réponse textuelle. Le mode "édition directe" coexiste avec les boutons manuels — c'est complémentaire, pas exclusif.

---

## 5. Flux principaux

### Flux A — Utilisateur envoie un message → Claude génère JSON-ops → proposition affichée

```
Angular (SessionDetail)     Forge.Api              Application               Infrastructure
        │                       │                       │                         │
  sendMessage()                 │                       │                         │
  [passe currentSpecContent     │                       │                         │
   en plus du message]          │                       │                         │
        ├─POST /messages────────►│                      │                         │
        │  {content, specContent}├─SendMessage cmd──────►│                        │
        │                       │                       ├─IMessageRepo.Add────────►│ INSERT Message(user)
        │◄─202 {messageId}───────┤◄──────────────────────┤                        │
        │                       │                       │                         │
        ├─GET /messages/stream──►│                       │                         │
        │ (EventSource)          ├─ClaudeStreamService   │                         │
        │                       │  .StreamAsync()────────►│                       │
        │                       │                       ├─IClaudeRunner.Run───────►│ Process.Start claude
        │                       │                       │                         │ (prompt + specContent injecté)
        │◄──SSE token───────────┤◄──────────────────────┤◄──stdout: {…JSON…       │
        │  (tokens: "{", …)     │                       │                         │
        │   [stream silencieux  │                       │                         │
        │    côté UI pendant    │                       │                         │
        │    accumulation JSON] │                       │                         │
        │                       │                       │ [EOF stdout]             │
        │                       │                       ├─Détection : StartsWith("{") OK
        │                       │                       ├─JsonDocument.Parse OK    │
        │                       │                       ├─SHA256(specContent)=hash │
        │                       │                       ├─Message.Create(assistant)│
        │                       │                       ├─IMessageRepo.Add─────────►│ INSERT Message(assistant)
        │                       │                       ├─SpecProposal.Create()    │
        │                       │                       ├─ISpecProposalRepo.Add───►│ INSERT spec_proposals
        │◄──SSE event:proposal──┤◄──────────────────────┤                         │
        │  {proposalId,         │                       │                         │
        │   operationsJson,     │                       │                         │
        │   baseSpecHash,       │                       │                         │
        │   messageId}          │                       │                         │
        │                       │                       │                         │
  [SpecProposalCard affichée    │                       │                         │
   inline dans le fil chat,     │                       │                         │
   status=pending,              │                       │                         │
   boutons Accept/Reject/Edit]  │                       │                         │
```

**Note** : pendant l'accumulation du stream JSON-ops, les tokens bruts `{`, `"op"`, `:`, `"add_section"`, etc. sont normalement visibles dans la zone streaming. Ce comportement peut être atténué côté UI : masquer l'affichage live des tokens si le premier token est `{` (heuristique), et afficher un message "Claude prépare une proposition..." à la place. Décision UI mineure, pas bloquante pour le gate.

### Flux B — Utilisateur clique Accept (cas nominal sans conflit)

```
Angular (SpecProposalCard)  Forge.Api              Application
        │                       │                       │
  onAccept(proposalId)           │                       │
  [passe currentSpecContent]     │                       │
        ├─POST /proposals/{id}/accept──────────────────►│
        │  {currentSpecContent}  │ ApplySpecProposal cmd │
        │                       │                       ├─GetProposal(id)
        │                       │                       ├─Guard: status==Pending ✓
        │                       │                       ├─Guard: session.status==Draft ✓
        │                       │                       ├─SHA256(currentSpecContent)
        │                       │                       │   == proposal.BaseSpecHash ✓
        │                       │                       ├─SpecOperationApplier.Apply()
        │                       │                       │   → newSpecContent
        │                       │                       ├─proposal.Accept()
        │                       │                       ├─ISpecProposalRepo.Update────►│ UPDATE status=Accepted
        │◄─200 {newSpecContent}─┤◄──────────────────────┤                             │
        │                       │                       │                             │
  [specContent.set(newSpecContent)
   card.status = 'accepted'
   acceptedSinceLastVersion++]
```

### Flux C — Conflit de hash

```
Angular (SpecProposalCard)  Forge.Api              Application
        │                       │                       │
  onAccept(proposalId)           │                       │
  [specContent modifié depuis   │                       │
   la proposition]              │                       │
        ├─POST /proposals/{id}/accept──────────────────►│
        │                       │                       ├─SHA256(currentSpecContent)
        │                       │                       │   != proposal.BaseSpecHash ✗
        │                       │                       ├─lève SpecConflictException
        │◄─409 Conflict─────────┤◄──────────────────────┤
        │  {message: "La spec   │                       │
        │   a changé..."}       │                       │
  [card.status = 'conflict'
   message UI affiché
   bouton "Redemander à Claude"]
```

### Flux D — Utilisateur clique Reject

```
Angular (SpecProposalCard)  Forge.Api              Application
        │                       │                       │
  onReject(proposalId)           │                       │
        ├─POST /proposals/{id}/reject──────────────────►│
        │                       │ RejectSpecProposal cmd │
        │                       │                       ├─proposal.Reject()
        │                       │                       ├─ISpecProposalRepo.Update────►│ UPDATE status=Rejected
        │◄─200 {proposalId}─────┤◄──────────────────────┤                             │
  [card.status = 'rejected'
   SPEC.md inchangé
   trace conservée en DB]
```

### Flux E — Utilisateur édite le JSON-ops puis accepte

```
[Card en mode Editable]
  onAccept(proposalId, editedOperationsJson)
        ├─POST /proposals/{id}/accept
        │  {currentSpecContent, editedOperationsJson}
        │                               ├─SpecOperationApplier.Apply(editedOps)
        │                               ├─proposal.Accept(editedOps)  -- EditedByUser=true
        │◄─200 {newSpecContent}─────────┤
  [specContent.set(newSpecContent)
   card.status = 'accepted' + badge "édité"]
```

---

## 6. Modèle de données

### Table `spec_proposals`

| Colonne | Type | Contraintes | Notes |
|---------|------|-------------|-------|
| `id` | INT AUTO_INCREMENT | PK | |
| `session_id` | INT | FK → `sessions(id)`, NOT NULL, Restrict | |
| `assistant_message_id` | INT | FK → `messages(id)`, NOT NULL, Restrict | Message assistant qui a produit la prop. |
| `base_spec_hash` | VARCHAR(64) | NOT NULL | SHA-256 hex du spec content à la génération |
| `operations_json` | LONGTEXT | NOT NULL | JSON brut généré par Claude |
| `status` | VARCHAR(20) | NOT NULL, DEFAULT 'Pending' | Enum : Pending / Accepted / Rejected |
| `edited_by_user` | TINYINT(1) | NOT NULL, DEFAULT 0 | 1 si l'utilisateur a modifié les ops |
| `created_at` | DATETIME | NOT NULL | UTC |
| `applied_at` | DATETIME | NULL | UTC — renseigné à l'Accept |

**Index** : `(session_id, status)` — pour lister les propositions pending d'une session.  
**Index** : `(assistant_message_id)` — unique, pour récupérer la proposition liée à un message.  
**Contrainte** : `UNIQUE (assistant_message_id)` — un message assistant produit au plus une proposition.

**Taille estimée** : un `operations_json` typique fait 500–2000 caractères. LONGTEXT est préventif (spec longue avec replace_section global).

### Migration

Nouvelle migration atomique `AddSpecProposals` ajoutée après les migrations MVP existantes, conformément au pattern [[EF Core Pomelo MariaDB conventions]] (migrations séquentielles, pas de rewrite d'Initial).

---

## 7. Détection question vs JSON-ops

### Contrat avec Claude (System Prompt)

Claude est instruit de produire **soit** :
- Une question de cadrage en texte Markdown ordinaire (commence par du texte)
- Une proposition JSON-ops qui commence **impérativement** par `{` comme premier caractère non-whitespace, et ne contient rien d'autre (pas de phrase introdutrice, pas de phrase conclusive)

La règle est rendue explicite dans le system prompt étendu (ADR-013) : "Si tu proposes une modification de la spec, ta réponse complète doit être uniquement le JSON. Pas de phrase avant, pas de phrase après."

### Algorithme de détection côté backend

Exécuté dans `ClaudeStreamService` après accumulation complète du stream (EOF stdout) :

```
1. trimmedResponse = accumulatedContent.Trim()
2. SI trimmedResponse est vide → traiter comme message texte vide
3. SI trimmedResponse[0] != '{' → message texte ordinaire (question de cadrage, CA5)
   → flux MVP inchangé : persiste Message(assistant), SSE event:complete
4. SI trimmedResponse[0] == '{' :
   a. Tenter JsonDocument.Parse(trimmedResponse)
   b. SI parse échoue → FALLBACK DÉGRADÉ (D6)
      → traiter comme message texte ordinaire
      → logger Warning "ClaudeRunner.InvalidJsonProposal"
   c. SI parse OK mais pas de propriété "operations" → message texte ordinaire
      (Claude a produit du JSON valide mais pas une proposition — cas rare)
   d. SI parse OK et "operations" présent → PROPOSITION
      → calculer SHA256(currentSpecContent) = baseSpecHash
      → persister Message(assistant, content = trimmedResponse)
      → persister SpecProposal(sessionId, messageId, baseSpecHash, trimmedResponse)
      → SSE event:proposal { proposalId, operationsJson, baseSpecHash, messageId }
```

**Fallback dégradé** (cas 4b — D6) : si Claude produit un JSON invalide (hallucination partielle), la réponse brute est affichée comme message texte. Le frontend proposera toujours les boutons "→ Spec (remplacer/ajouter)" du MVP. L'utilisateur peut manuellement récupérer le contenu. Pas de blocage.

### Schéma JSON-ops formel

(Voir ADR-012 pour la définition exhaustive. Résumé ici.)

```json
{
  "$schema": "https://json-schema.org/draft/2020-12",
  "type": "object",
  "required": ["baseSpecHash", "operations"],
  "properties": {
    "baseSpecHash": { "type": "string", "minLength": 64, "maxLength": 64 },
    "operations": {
      "type": "array",
      "minItems": 1,
      "items": {
        "type": "object",
        "required": ["op"],
        "oneOf": [
          { "required": ["op","name","content"],
            "properties": { "op": {"const": "add_section"}, "name": {"type":"string"}, "content": {"type":"string"}, "position": {"type":"string"} } },
          { "required": ["op","name","content"],
            "properties": { "op": {"const": "replace_section"}, "name": {"type":"string"}, "content": {"type":"string"} } },
          { "required": ["op","name","content"],
            "properties": { "op": {"const": "append_to_section"}, "name": {"type":"string"}, "content": {"type":"string"} } },
          { "required": ["op","section","id","content"],
            "properties": { "op": {"const": "update_item"}, "section": {"type":"string"}, "id": {"type":"string"}, "content": {"type":"string"} } },
          { "required": ["op","section","id"],
            "properties": { "op": {"const": "delete_item"}, "section": {"type":"string"}, "id": {"type":"string"} } }
        ]
      }
    }
  }
}
```

Validation côté backend dans `SpecOperationApplier` : si le JSON parsé ne respecte pas ce schéma (op inconnue, champs requis manquants), l'apply lève une `SpecOperationException` avec le détail de l'erreur. Pas de panique silencieuse.

---

## 8. `SpecOperationApplier` — Algorithme

Voir ADR-015 pour la spec algorithmique complète. Résumé ici.

### Parsing du Markdown

Le Markdown d'une SPEC.md suit des conventions structurées (RG8) :
- **Sections** : lignes commençant par `## ` (niveau 2, pas d'autre niveau dans la structure canonique)
- **Items RG** : lignes correspondant au pattern `^\s*-\s+\*\*RG\d+\*\*\s*[—–-]`
- **Items CA** : lignes correspondant au pattern `^\s*-\s+\*\*CA\d+\*\*\s*[—–-]`

L'algorithme parse le Markdown en une liste ordonnée de blocs :
```
Block = { type: "section" | "item" | "text", name?: string, id?: string, lines: string[] }
```

Chaque section commence à une ligne `## ` et court jusqu'à la section suivante (ou la fin). Les items RG/CA sont identifiés à l'intérieur de leurs sections.

### Application des opérations

Ordre d'application : les ops sont appliquées **séquentiellement dans l'ordre du tableau**. Une op peut dépendre de la state après la précédente (ex : add_section puis append_to_section sur la même section).

| Op | Comportement | Si cible inexistante |
|----|-------------|---------------------|
| `add_section` | Insère une nouvelle section `## name` au `position` spécifié | Insère à la fin si position introuvable |
| `replace_section` | Remplace tout le contenu d'une section existante | Lève `SpecOperationException("Section '{name}' not found")` |
| `append_to_section` | Ajoute le contenu à la fin d'une section (avant la prochaine `## `) | Lève `SpecOperationException` |
| `update_item` | Remplace la ligne d'un item RG/CA identifié par `id` dans `section` | Lève `SpecOperationException("Item '{id}' not found in section '{section}'")` |
| `delete_item` | Supprime la ligne d'un item par `id` | Lève `SpecOperationException` |

### Cas d'erreur et surface

Les `SpecOperationException` sont capturées dans `ApplySpecProposalCommand` et retournées au frontend avec HTTP 422 (Unprocessable Entity) et un message actionnable. L'utilisateur peut alors passer en mode Editable sur la carte pour corriger le JSON.

### Recomposition

Après application de toutes les ops, les blocs sont sérialisés en Markdown en respectant une ligne vide entre chaque section (convention SPEC.md).

---

## 9. Spec renderer Angular — Conventions

Le composant `<spec-proposal-card>` en mode Compact affiche un résumé des opérations sans parser le Markdown côté Angular (le parsing se fait côté backend). Il utilise les métadonnées du JSON-ops directement :

- `op: "add_section"`, `name: "Règles métier"` → badge vert "+ Section : Règles métier"
- `op: "replace_section"`, `name: "Objectif"` → badge orange "~ Section : Objectif"
- `op: "append_to_section"`, `name: "Règles métier"`, `content: "- **RG8** —..."` → badge vert "+ Item dans : Règles métier"
- `op: "update_item"`, `id: "RG7"` → badge orange "~ RG7"
- `op: "delete_item"`, `id: "CA3"` → badge rouge "- CA3"

En mode Expanded, le `content` de chaque op est affiché en texte brut (Markdown non rendu — cohérent avec la textarea spec existante qui est monospace).

En mode Editable, la textarea affiche le `operations` array uniquement (pas le `baseSpecHash`) pour minimiser les erreurs de manipulation utilisateur. Le backend accepte aussi bien le JSON complet que le tableau seul (handler normalise).

**Identification des sections par nom** : les noms de sections dans le JSON-ops doivent correspondre exactement aux titres `## ` du SPEC.md (casse et accents inclus, ex : "Règles métier" et non "Regles metier"). Claude est instruit de reprendre les noms exacts du SPEC.md injecté en contexte — c'est la principale source de fiabilité.

**Limite** : si le SPEC.md de la session ne suit pas la structure canonique (RG8), le `SpecOperationApplier` peut échouer sur des `section not found`. Dans ce cas, l'utilisateur reçoit une erreur 422 et peut basculer en mode Editable pour corriger.

---

## 10. Mapping CA → composant

| Critère | Composant réalisant | ADR associé |
|---------|--------------------|----|
| **CA1** — Claude propose diff pour nouvelle RG | `ClaudeStreamService` (détection) + `SpecProposal.Create` + SSE event:proposal + `SpecProposalCardComponent` | ADR-013, ADR-011, ADR-014 |
| **CA2** — Accept → SPEC.md mis à jour | `ApplySpecProposalCommand` + `SpecOperationApplier` + frontend `specContent.set(newSpecContent)` | ADR-011, ADR-015 |
| **CA3** — Reject → SPEC.md inchangé + trace | `RejectSpecProposalCommand` + `SpecProposal.Reject()` + DB status=Rejected | ADR-011 |
| **CA4** — Édition du diff avant Accept | Mode Editable de `SpecProposalCardComponent` + `ApplySpecProposalCommand(editedOps)` + `EditedByUser=true` | ADR-014, ADR-012 |
| **CA5** — Ambiguïté → question (pas de diff) | `ClaudeStreamService` détection StartsWith("{") → false → flux texte ordinaire | ADR-013 |
| **CA6** — Status frozen → pas de diff proposé | Guard `session.Status == Draft` dans `ApplySpecProposalCommand` + frontend désactive textarea + message UI | ADR-016 |
| **CA7** — Rechargement → restauration à l'identique | `SpecProposal` persistée en DB + `GET /sessions/{id}/proposals` au chargement + `proposalMap` reconstitué | ADR-011 |
| **CA8** — Historique : diff appliqué visible et tracé | `SpecProposal` persistée avec `AssistantMessageId` + statut `Accepted` lisible dans le fil de conversation | ADR-011 |

Tous les 8 critères sont couverts.

---

## 11. Notes vault citées

Les notes suivantes du vault `C:\dev\cerveau` ont alimenté les décisions de cette architecture :

- `[[Forge - Produit MVP Architecture]]` — base complète du MVP à amender. Structure des couches, liste des ADRs existants (ADR-001 à ADR-010), modèle de données initial. Réutilisé pour tout le socle.
- `[[Pattern SSE backend .NET + EventSource Angular]]` — le nouvel SSE event `proposal` s'insère dans le pattern à 3 events existant (token/complete/error) en ajoutant un 4e type. Pattern `IAsyncEnumerable` + flush après chaque event réutilisé tel quel.
- `[[EF Core Pomelo MariaDB conventions]]` — piège 1 (FK absentes si non déclarées avec `HasOne/HasForeignKey`) appliqué à `SpecProposalConfiguration`. Migration atomique `AddSpecProposals` dans la séquence existante. Pattern SQLite InMemory pour les tests.
- `[[Claude Code CLI en mode print]]` — `--append-system-prompt` pour étendre le system prompt sans perdre les skills. Coût latence (~100s premier token) inchangé. Anti-pattern `--allowedTools Write` confirmé non pertinent.
- `[[Tests integration ASP.NET Core + SQLite InMemory]]` — pattern réutilisé pour tester `ApplySpecProposalCommand` et `RejectSpecProposalCommand` avec `WebApplicationFactory`.

---

## 12. Sujets candidats à `/forge:remember` après build

1. **Pattern "détection JSON-ops dans un stream SSE"** — accumulation complète puis StartsWith("{") + JsonDocument.Parse + dispatch vers deux chemins (proposition vs message). Nouveau pattern, réutilisable pour tout agent LLM qui produit des opérations structurées.
2. **Pattern `SpecOperationApplier` — AST Markdown léger par regex** — parsing de Markdown structuré en blocs section/item sans librairie externe, application d'opérations sémantiques, recomposition. Utile pour tout produit manipulant des documents Markdown à structure canonique.
3. **Pattern concurrence optimiste par hash de contenu** — `baseSpecHash` SHA-256 + comparaison à l'apply. Plus simple qu'un row-version ou lock pessimiste pour un scenario mono-utilisateur avec édition manuelle possible.
4. **Pattern inline proposal card dans un fil de conversation** — affichage d'un artefact interactif (Accept/Reject/Edit) inline dans un fil de messages LLM. Interface entre message assistant et action utilisateur sans split de page.
5. **Pattern `SendMessageCommand` enrichi avec `currentSpecContent`** — passer le contexte courant du frontend au backend lors de chaque envoi de message, pour que le backend puisse le signer (hash) et l'injecter dans le prompt Claude sans aller chercher la "dernière version DB" (qui peut être obsolète si l'utilisateur a édité sans sauvegarder).

---

*Gate humain requis avant /forge:build. ADR-013 (system prompt + détection) et ADR-015 (algorithme SpecOperationApplier) sont les plus risqués — les valider en priorité.*
