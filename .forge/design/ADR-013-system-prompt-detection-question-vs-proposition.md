# ADR-013 — System prompt étendu et détection question vs proposition

**Statut** : Accepté  
**Date** : 2026-06-08  
**Décisions de référence** : RG1 (soit question, soit JSON-ops — jamais les deux), CA5 (question si ambigu), D6 (JSON structuré)  
**Amende** : `ClaudeOptions.AppendSystemPrompt` existant (ADR-001, pattern [[Claude Code CLI en mode print]])

---

## Contexte

Le `AppendSystemPrompt` actuel guide Claude vers la production d'un Markdown SPEC.md. La feature "édition directe" exige que Claude soit capable de produire deux types de sorties mutuellement exclusifs (RG1) :
1. Une question de cadrage en texte Markdown (CA5 — quand l'intent est ambigu)
2. Un JSON-ops strict commençant par `{` (CA1 — quand l'intent est clair et le diff faisable)

La détection côté backend doit être fiable, simple, et robuste aux hallucinations partielles de Claude.

---

## Décision

### System prompt étendu

Le `AppendSystemPrompt` existant est complété (pas remplacé) avec le bloc suivant. L'instruction de base ("Tu es l'assistant produit...") est conservée en préambule.

**Bloc ajouté** (environ 500 tokens) :

```
MODE EDITION DIRECTE ACTIVÉ.

A chaque message utilisateur, tu dois choisir EXACTEMENT UNE des deux réponses possibles :

OPTION A — QUESTION DE CADRAGE
Si le message est ambigu, incomplet, ou si tu ne peux pas produire un diff fiable sans plus d'information :
Réponds avec une question en texte Markdown ordinaire.
Ta réponse commence par du texte (pas par '{').
Exemple : "Peux-tu préciser si RG8 s'applique aussi aux exports Jira ou uniquement au chat ?"

OPTION B — PROPOSITION DE MODIFICATION (JSON-ops)
Si le message est suffisamment précis pour produire un diff sur le SPEC.md :
Ta réponse complète doit être UNIQUEMENT le JSON suivant, et rien d'autre.
Pas de phrase avant le JSON. Pas de phrase après le JSON. Juste le JSON.
Le contenu du SPEC.md courant t'est fourni dans le contexte système — utilise-le comme base.

Format obligatoire :
{
  "baseSpecHash": "<VALEUR_FOURNIE_EN_CONTEXTE>",
  "operations": [
    OPÉRATIONS_ICI
  ]
}

Les 5 opérations disponibles :

1. Ajouter une section :
   {"op":"add_section","name":"Nom de la section","content":"## Nom de la section\n\nContenu...","position":"after:SectionPrecedente"}

2. Remplacer une section entière :
   {"op":"replace_section","name":"Objectif","content":"## Objectif\n\nNouveau contenu..."}

3. Ajouter du contenu à la fin d'une section :
   {"op":"append_to_section","name":"Règles métier","content":"- **RG8** — Nouvelle règle."}

4. Mettre à jour un item existant (RG ou CA) :
   {"op":"update_item","section":"Règles métier","id":"RG7","content":"- **RG7** — Texte mis à jour."}

5. Supprimer un item :
   {"op":"delete_item","section":"Critères d'acceptation","id":"CA3"}

RÈGLES ABSOLUES :
- Utilise les noms de sections EXACTEMENT comme ils apparaissent dans le SPEC.md courant (casse et accents inclus).
- Les identifiants d'items ("id") sont de la forme RG1, CA1, H1, Q1 (jamais de texte libre).
- Une proposition peut contenir plusieurs opérations (ex : ajouter RG8 + CA8 correspondant = 2 opérations).
- Si tu n'es pas certain de produire un diff correct, choisis l'OPTION A (question).
- JAMAIS de texte en dehors du JSON quand tu choisis l'OPTION B.
```

### Injection du contenu SPEC.md courant

À chaque invocation `ClaudeProcessRunner`, le contenu courant du SPEC.md (reçu du frontend via `SendMessageCommand`) et son hash sont injectés dans le prompt système contextuel. Le `BuildPrompt` de `ClaudeStreamService` est étendu pour préfixer le message avec :

```
[SPEC.MD COURANT — BASE DE TON TRAVAIL]
baseSpecHash: <sha256>

<contenu complet du SPEC.md>

[FIN SPEC.MD]
```

Cet injection est faite dans le prompt texte (stdin), pas dans `--append-system-prompt` (qui est un argument statique configuré dans `appsettings`). Cela permet de passer un contenu dynamique sans reconstruire les arguments CLI à chaque fois.

### Algorithme de détection côté backend

Exécuté dans `ClaudeStreamService` après EOF stdout (accumulation complète) :

```
trimmed = accumulated.Trim()

SI trimmed.Length == 0
  → message texte vide, log Warning, flux ordinaire

SI trimmed[0] != '{'
  → OPTION A : message texte (question de cadrage)
  → Persiste Message(assistant, content = trimmed)
  → SSE event:complete ordinaire

SI trimmed[0] == '{'
  → Tenter JsonDocument.Parse(trimmed)
  SI parse échoue
    → FALLBACK DÉGRADÉ
    → Logger Warning "ClaudeRunner.InvalidJsonProposal"
    → Persiste Message(assistant, content = trimmed)
    → SSE event:complete ordinaire
  SI parse OK et pas de propriété "operations"
    → Traiter comme texte (JSON valide mais pas une proposition)
    → Persiste Message(assistant, content = trimmed)
    → SSE event:complete ordinaire
  SI parse OK et "operations" présent
    → OPTION B : proposition JSON-ops
    → SHA256(currentSpecContent) = baseSpecHash
    → Persiste Message(assistant, content = trimmed)
    → Persiste SpecProposal(sessionId, messageId, baseSpecHash, trimmed)
    → SSE event:proposal { proposalId, operationsJson, baseSpecHash, messageId }
```

**Robustesse contre le cas "Claude produit du JSON dans une phrase"** : RG1 impose "jamais les deux dans le même tour". Si Claude hallucine une phrase avant le JSON (ex : "Voici ma proposition : {...}"), `trimmed[0]` sera `V` (ou une lettre quelconque) → détecté comme OPTION A → traité comme texte ordinaire. Le JSON est perdu mais l'utilisateur voit la réponse textuelle et peut redemander. Ce cas est rare si le system prompt est bien rédigé.

**Cas "Claude produit `{ et puis du texte après le JSON"** : le `JsonDocument.Parse` échoue sur le JSON invalide (texte après `}`) → FALLBACK DÉGRADÉ → message texte. Là encore, rare avec le system prompt strict.

### Événements SSE

Le 4e type d'événement SSE `proposal` s'ajoute aux 3 existants (token / complete / error) :

```
event: proposal
data: {"proposalId": 42, "operationsJson": "{...}", "baseSpecHash": "abc...", "messageId": 17}
```

Cet event remplace `complete` dans le cas d'une proposition (le frontend ne doit pas traiter à la fois `complete` et `proposal` pour le même tour). Le backend émet soit `complete`, soit `proposal`, jamais les deux.

---

## Justification

**`--append-system-prompt` vs `--system-prompt`** : `--append-system-prompt` est la seule option compatible avec la conservation des skills et hooks de l'utilisateur (ADR-001, [[Claude Code CLI en mode print]]). `--system-prompt` remplacerait le contexte complet. La feature ne change pas ce principe.

**Injection dynamique dans stdin vs argument CLI** : le `baseSpecHash` et le contenu SPEC.md sont dynamiques par session. Ils passent via stdin (prompt texte) pour éviter tout argument CLI dynamique — cohérent avec ADR-001 et ADR-005 (prompt via stdin only).

**Détection `StartsWith("{")` strict** : la simplicité est une force. Une regex `^\s*\{` (premier caractère non-whitespace est `{`) suffit. Pas de NLP, pas de classificateur. La règle est complémentaire à la discipline du system prompt. Faux positifs (JSON valide non-props) → traités comme texte, sans dommage.

**Accumulation complète avant détection** : contrairement au MVP où les tokens sont streamés en temps réel, la détection nécessite la réponse complète. Les tokens du JSON brut sont donc streamés côté frontend pendant l'accumulation (l'utilisateur voit défiler les `{`, `"op"`, etc.). Cela peut paraître étrange. Deux options :
- Option retenue : stream silencieux (UI masque le stream live si premier token = `{`, affiche "Claude prépare une proposition...") — décision UI mineure, pas un ADR.
- Option alternative : ne pas streamer les tokens quand on détecte `{` en premier token → nécessiterait une modification du streaming lui-même. Plus complexe.

---

## Risques et contre-mesures

**R1 — Claude ignore le system prompt et produit du texte + JSON mixé** :  
Contre-mesure : détection `StartsWith("{")` traite le tout comme texte → fallback gracieux. L'utilisateur peut redemander explicitement "propose une modification".

**R2 — Claude produit un JSON qui supprime tout (`replace_section` sur "Objectif" + "Règles métier" + "Critères d'acceptation" avec contenu vide)** :  
Contre-mesure : `minLength: 1` dans le JSON Schema bloque le contenu vide. Pour un contenu réducteur (mais non vide), le gate utilisateur (mode Expanded sur la carte avant accept) est la dernière ligne de défense. Versioning manuel disponible pour rollback (D1).

**R3 — Coût tokens : +500 tokens dans l'AppendSystemPrompt**  
Les 500 tokens sont constants par invocation. Sur un budget typique de 2000–4000 tokens d'input (historique + spec + message user), cela représente 12–25% d'augmentation. Acceptable pour un MVP.

**R4 — `baseSpecHash` dans le system prompt peut être exfiltré**  
Le hash SHA-256 du contenu spec est non-sensible (c'est un hash, pas le contenu). Pas de risque.

---

## Alternatives écartées

- **Endpoint séparé "mode question" vs "mode proposition"** : l'utilisateur ne devrait pas choisir le mode — Claude le fait selon RG1. Deux endpoints complexifieraient l'UI sans bénéfice. Écarté.
- **Classifier ML côté backend** pour détecter l'intent : over-ingénierie massive. Le system prompt bien rédigé est 95% de la solution. Écarté.
- **`--bare` pour réduire la latence** : proposé dans [[Claude Code CLI en mode print]] comme optimisation V2. Perturberait les skills forge si activé en MVP. Écarté pour cette feature.
- **Streamer en deux phases (détecter le premier `{` en cours de stream)** : nécessiterait de bufferiser le stream et d'altérer le pattern `IAsyncEnumerable` existant. Complexité disproportionnée pour MVP. Écarté.

---

## Impact

**Sur le code** :
- `ClaudeStreamService` : modifié pour recevoir `currentSpecContent`, appeler la détection, émettre event:proposal ou event:complete
- `ClaudeOptions` : `AppendSystemPrompt` étendu (valeur dans `appsettings.json` ou variable d'environnement)
- `SendMessageCommand` : étendu avec `string CurrentSpecContent` (reçu du frontend)
- `MessagesController` : DTO de la command `SendMessage` étendu avec `CurrentSpecContent`
- `MessagesApiService` (Angular) : méthode `send()` étendue pour passer `specContent`
- `SessionDetailComponent` : `sendMessage()` passe `specContent` lors de l'appel

**Sur la sécurité** : le contenu SPEC.md est injecté dans le prompt de Claude. Ce contenu est créé par l'utilisateur — pas de risque d'injection externe. Le hash est non-sensible.

**Sur la performance** : +500 tokens statiques dans le system prompt. Latence du premier token inchangée (~100s comme documenté dans [[Claude Code CLI en mode print]]). Durée totale légèrement allongée si la spec est longue (son contenu complet est dans le prompt).

**Sur les tests** :
- Test unitaire : `ClaudeStreamService` avec IClaudeRunner retournant `{...JSON valide...}` → event:proposal émis
- Test unitaire : retour texte ordinaire → event:complete émis
- Test unitaire : retour JSON invalide → event:complete émis (fallback dégradé), Warning loggé
- Test unitaire : retour JSON valide sans "operations" → event:complete émis
