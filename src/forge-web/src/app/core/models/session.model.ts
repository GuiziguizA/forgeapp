// Status sérialisé en string PascalCase par le backend (s.Status.ToString())
export type SessionStatus = 'Draft' | 'Validated' | 'Archived';

export interface Session {
  id: number;
  title: string;
  status: SessionStatus;
  jiraProjectKey: string | null;
  currentSpecContent: string | null;
  createdAt: string;
  updatedAt: string;
}

export interface CreateSessionPayload {
  title: string;
  jiraProjectKey?: string | null;
}
