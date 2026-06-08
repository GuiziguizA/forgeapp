# DEC-20260606-1945 — ADR-007 tranché : Rovo MCP officiel + HTTP + API token

**Date** : 2026-06-06 19:45
**Contexte** : ADR-007 (statut `Proposé` depuis le design initial) bloquait le sprint Jira réel et empêchait le passage en GO du verdict QA.
**Décision** : ADR-007 passé à `Accepté` avec 6 décisions finales — serveur Rovo MCP officiel sur `https://mcp.atlassian.com/v1/mcp/authv2`, transport HTTP/JSON-RPC 2.0, auth API token classique Atlassian, outils `createJiraIssue` + `editJiraIssue` + `getJiraIssue`, env vars `JIRA_MCP_URL` + `ATLASSIAN_API_TOKEN` + `ATLASSIAN_CLOUD_ID`, mode plain text en MVP (ADF reporté V2).
**Alternatives écartées** :
- Communautaire `@aashari/mcp-server-atlassian-jira` stdio : moins pérenne, ré-introduit le pattern `Process.Start` déjà identifié comme fragile (cf. dette ClaudeProcessRunner). Conservé en **fallback documenté** si l'org Atlassian du user n'autorise pas le mode API token.
- OAuth 2.1 : nécessaire seulement en multi-tenant (V5). MVP mono-user → l'API token est suffisant et plus simple à configurer.
- Implémentation MCP maison : trop coûteuse, hors scope.
**Lien** : ADR-007, CA12, CA13, CA15, H9, Q4
**Sources de validation** :
- Atlassian Rovo MCP Server docs (Getting Started, Authentication, Admin Controls)
- atlassian/atlassian-mcp-server GitHub
- Doc deprecation endpoint `/v1/sse` au 30 juin 2026
