// Role sérialisé en string PascalCase par le backend (enum.ToString() dans SessionDto pattern)
export type MessageRole = 'User' | 'Assistant';

export interface Message {
  id: number;
  sessionId: number;
  role: MessageRole;
  content: string;
  sequenceIndex: number;
  createdAt: string;
}
