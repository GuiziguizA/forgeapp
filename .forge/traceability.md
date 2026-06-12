# Matrice de tracabilite -- MVP Forge
**Produite par** : Revue QA independante
**Date** : 2026-06-08 (mise a jour post sprints correctifs)
**Source** : SPEC.md (CA1-CA15) + ARCHITECTURE.md

| CA  | Description courte                | Composant(s) (chemin)                                                                                         | Test(s) (chemin + nom)                                                                                                                           | Statut |
|-----|-----------------------------------|---------------------------------------------------------------------------------------------------------------|--------------------------------------------------------------------------------------------------------------------------------------------------|--------|
| CA1 | Creation session -> draft + redirect | SessionsController.cs:23 + CreateSessionCommand.cs:11 + SessionRepository.cs:14 + Session.cs:19          | SessionsEndpointsTests.cs PostSessions_WithValidTitle_Returns201AndPersistsDraft + CreateSessionCommandTests.cs:17 CreateSession_WithInitialContext_PersistsContext + sessions-list.component.spec.ts CA1 | CONFORME |
| CA2 | Message user persiste (role, horodatage UTC, sequence) | MessagesController.cs:33 + SendMessageCommand.cs:13 + MessageRepository.cs:13                    | MessagesEndpointsTests.cs:22 PostMessage_OnDraftSession_Returns202AndPersistsUserMessage                                                         | CONFORME |
| CA3 | Reponse assistant streame SSE + persistee apres stream | MessagesController.cs:65 + ClaudeStreamService.cs + ClaudeProcessRunner.cs                      | MessagesEndpointsTests.cs:58 PostMessage_StreamsAssistantTokens_AndPersistsCompleteAssistantMessage + ClaudeStreamServiceTests.cs:31             | CONFORME |
| CA4 | Sauvegarde spec -> nouvelle version incrementee        | SpecVersionsController.cs:22 + SaveSpecVersionCommand.cs:10 + SpecVersionRepository.cs:14       | SaveSpecVersionCommandTests.cs Handle_FirstSave_CreatesVersionNumberOne + Handle_SubsequentSave_IncrementsVersionNumber                          | CONFORME |
| CA5 | Liste 3 versions avec numero + horodatage, lisibles    | SpecVersionsController.cs:36 + ListSpecVersionsQuery + SpecVersionRepository.cs:22               | SpecVersionsEndpointsTests.cs GetSpecVersions_OnSessionWith3Versions_ReturnsAllInOrder                                                           | CONFORME |
| CA6 | Transition draft -> validated + bouton Envoyer desactive | SessionsController.cs:66 + ValidateSessionCommand.cs:9 + Session.cs:39 + template Angular      | SessionTransitionTests.cs ValidateSession_WhenDraft_ReturnsValidatedStatus + SessionTests.cs + session-detail.component.spec.ts CA6             | CONFORME |
| CA7 | Transition validated -> archived + filtre liste        | SessionsController.cs:82 + ArchiveSessionCommand.cs:9 + SessionRepository.cs:33                  | SessionTransitionTests.cs ArchiveSession_WhenValidated_ReturnsArchivedStatus + SessionTests.cs + sessions-list.component.spec.ts CA7             | CONFORME |
| CA8 | Persistance apres redemarrage                          | ForgeDbContext.cs + SessionRepository.cs + EF Core migrations                                     | PersistenceTests.cs SessionsAndContent_Survive_ContextRecreation                                                                                 | CONFORME |
| CA9 | Sauvegarde spec 5000 chars < 500 ms                    | SpecVersionRepository.cs:14 AddAsync (INSERT direct)                                              | PerfTests.cs SaveSpecVersion_With5000Chars_CompletesUnder500ms (seuil 2000 ms, DEROGATION documentee) + SaveSpecVersionCommandTests.cs           | PARTIEL |
| CA10 | Erreur Claude -> message actionnable, pas de message partiel | MessagesController.cs:96 + ClaudeStreamService.cs:51 + ClaudeProcessRunner.cs:84           | ClaudeStreamServiceTests.cs StreamAsync_WhenRunnerThrows_PropagatesClaudeExceptionWithoutPersistingMessage                                       | CONFORME |
| CA11 | Liste paginee 10/page, tri UpdatedAt DESC              | SessionsController.cs:53 + ListSessionsQuery.cs + SessionRepository.cs:24 ListAsync             | SessionsEndpointsTests.cs GetSessions_WithMoreThan10_PaginatesAndOrdersByUpdatedAtDesc + PersistenceTests.cs SessionRepository_OrdersBy_UpdatedAtDesc_AndPaginates | CONFORME |
| CA12 | Export Jira : Epic + N taches, IDs persistes           | ExportController.cs:23 + ExportJiraCommand.cs + RealJiraMcpClient.cs + JiraExportRepository.cs   | ExportJiraCommandTests.cs Handle_FirstExport_CreatesEpicAndFiveTasks + RealJiraMcpClientTests.cs CreateEpicAsync_OnSuccessfulResponse_ReturnsIssueKey | CONFORME |
| CA13 | Re-export idempotent : update existants + cree nouveau | ExportJiraCommand.cs:85-108 + JiraExportRepository.cs                                            | ExportJiraCommandTests.cs Handle_ReExport_UpdatesExistingAndCreatesNew + RealJiraMcpClientTests.cs UpdateEpicAsync_ReturnsSameIssueKey           | CONFORME |
| CA14 | Export bloque si session draft                         | ExportJiraCommand.cs:44 + template Angular (bouton conditionnel @if Validated)                   | ExportJiraCommandTests.cs Handle_SessionIsDraft_ThrowsInvalidOperationException + session-detail.component.spec.ts CA14                         | CONFORME |
| CA15 | Erreur MCP Jira -> etat coherent (pas de partiel)      | ExportJiraCommand.cs:112-117 (MCP avant SaveChanges) + JiraExportRepository.cs                   | ExportJiraCommandTests.cs Handle_JiraMcpFails_ThrowsJiraMcpExceptionWithNoDbCommit + RealJiraMcpClientTests.cs CreateEpicAsync_OnHttp401_ThrowsJiraMcpException | CONFORME note |

## Legende
- CONFORME : implemente + teste adequatement + comportement conforme au Given/When/Then
- PARTIEL : implemente mais test insuffisant, ou ecart mineur avec la spec
- BLOQUANT : non implemente ou ecart majeur avec la spec

## Notes sur les statuts

**CA9 PARTIEL** : Le seuil de 500 ms est remplace par 2000 ms en test (derogation documentee dans DEC-20260606-2100 et inline). Acceptable pour MVP si suivi en production.

**CA15 CONFORME note** : Le test verifie que SaveChangesAsync n est pas appele si le MCP echoue. La garantie de transaction est incomplete : si certains appels MCP reussissent et d autres echouent, les appels MCP deja emis ne sont pas rollbackes (atomicite uniquement cote base, pas cote Jira). Conforme a la spec (la spec ne demande pas de rollback Jira). Invariant documente.

## Matrice SPEC-edition-directe.md (CA1-CA8) -- revue 2026-06-12

| CA  | Description courte | Composant(s) | Test(s) | Statut |
|-----|--------------------|--------------|---------|--------|
| CA1 | Message user -> Claude propose un diff visible | ClaudeStreamService.cs + SpecProposal + spec-diff-review.component.ts | ClaudeStreamServiceTests.cs:110 (CA1) | CONFORME |
| CA2 | Accepter -> SPEC.md mis a jour + confirmation | ApplySpecProposalCommand.cs + session-detail.component.ts:acceptProposal | SpecProposalsEndpointsTests.cs:72 + SpecProposalCommandsTests.cs:52 | CONFORME |
| CA3 | Rejeter -> SPEC.md inchange + statut Rejected | RejectSpecProposalCommand.cs | SpecProposalCommandsTests.cs:157 + SpecProposalsEndpointsTests.cs:166 | CONFORME |
| CA4 | Editer le diff avant accept | spec-diff-review.component.ts + ApplySpecProposalCommand (editedOperationsJson) | SpecProposalCommandsTests.cs:106 | CONFORME |
| CA5 | Message ambigu -> question, pas de diff | ClaudeStreamService.DetectProposal | ClaudeStreamServiceTests.cs:140 | CONFORME |
| CA6 | Spec frozen -> verrouillage, pas de diff | ApplySpecProposalCommand (422) + textarea disabled | SpecProposalCommandsTests.cs:89 + SpecProposalsEndpointsTests.cs:101 | PARTIEL |
| CA7 | Rechargement -> conversation + spec restaurees | GetSessionQuery (CurrentSpecContent) + GetSpecProposalDiffQuery | (couvert indirectement, pas de test dedie proposition Pending) | PARTIEL |
| CA8 | Diff accepte reste visible et trace | SpecProposal Accepted + GET /spec-proposals/{id}/diff | SpecProposalCommandsTests.cs:66 (persistance), re-affichage non teste | PARTIEL |

**CA6 PARTIEL** : la protection backend (422) + UI (input desactive) est en place, mais le critere "Claude indique le verrouillage" n'est ni encode dans le system prompt ni teste (RG7 idem).
**CA7/CA8 PARTIEL** : mecanismes presents, manque de tests E2E dedies (rechargement avec proposition Pending ; consultation d'un diff Accepted).

## Features livrees hors-spec (a specifier) -- 2026-06-12

| Feature | Composant(s) | Test(s) | Statut |
|---------|--------------|---------|--------|
| Devalidation Validated->Draft | Session.ReturnToDraft + RevertSessionToDraftCommand.cs + SessionsController.cs:revert-to-draft | SessionsEndpointsTests.cs:88 + SessionTransitionTests RevertToDraft_WhenValidated | CONFORME |
| Devalidation Archived->Draft | Session.ReturnToDraft (restreint a Validated, revue 2026-06-12) | SessionTransitionTests RevertToDraft_WhenArchived_ThrowsDomainException | DECIDE : Archived terminal, transition interdite (CONFORME) |
| Propositions Pending au revert | RevertSessionToDraftCommand.cs (decision documentee inline) | n/a (invariant : contenu fige en Validated + garde BaseSpecHash) | CONFORME (decision tracee) |
| Charger une version (restore) | RestoreSpecVersionCommand.cs + SpecVersionsController.cs:restore | SpecVersionsEndpointsTests.cs (Draft 200, Validated 422, cross-session 404) | CONFORME |
| Rendu Markdown spec | markdown-view.component.ts (marked + [innerHTML]) | session-detail/spec-versions specs | CONFORME avec reserve (XSS defense-in-depth : voir audit securite) |
| Badge "version de travail" | session-detail.component.ts:workingVersionLabel/matchedVersion | session-detail.component.spec.ts:179 | PARTIEL (comparaison sans normalisation CRLF) |
| Sync CurrentSpecContent au Save | SaveSpecVersionCommand.cs | SpecVersionsEndpointsTests.cs restore (indirect) | CONFORME non trace (pas d'ADR) |

## Historique des revues

| Date | Revision | Statuts |
|---|---|---|
| 2026-06-06 | REVIEW-20260606.md | CA1 PARTIEL, CA9 PARTIEL, CA12 PARTIEL, CA15 PARTIEL. Verdict NO-GO 3 bloquants |
| 2026-06-08 | REVIEW-20260608.md | CA1-CA15 tous CONFORMES sauf CA9 PARTIEL (derogation documentee). Verdict GO conditionnel |
| 2026-06-12 | forge:review (edition-directe + lifecycle) | CA1-CA5 CONFORMES, CA6/CA7/CA8 PARTIEL. Features lifecycle livrees mais Archived->Draft non specifie + tests limite manquants. Verdict NO-GO conditionnel |
| 2026-06-12 | forge:build P2 (correctifs review) | Archived->Draft interdit (terminal) + test ; test IDOR restore cross-session 404 ; decision propositions Pending documentee. Tests : App 46/46, Api ciblé 13/13, front 30/30. P2 leve. Restent P3 (CRLF badge, tests CA7/CA8, defense XSS) + P4 |
