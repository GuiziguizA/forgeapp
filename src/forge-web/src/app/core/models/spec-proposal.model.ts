export type SpecProposalStatus = 'Pending' | 'Accepted' | 'Rejected';

export interface SpecProposal {
  id: number;
  sessionId: number;
  assistantMessageId: number;
  baseSpecHash: string;
  operationsJson: string;
  status: SpecProposalStatus;
  createdAt: string;
  appliedAt: string | null;
  editedByUser: boolean;
}

export interface ProposalEvent {
  proposalId: number;
  messageId: number;
  operationsJson: string;
  baseSpecHash: string;
}

export interface ApplySpecProposalResult {
  proposalId: number;
  newSpecContent: string;
}
