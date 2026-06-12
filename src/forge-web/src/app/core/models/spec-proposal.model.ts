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

export type SpecDiffChangeType = 'add' | 'delete' | 'modify';

/** Un changement unitaire d'une proposition, rendu façon merge-request. */
export interface SpecDiffHunk {
  opIndex: number;
  op: string;
  changeType: SpecDiffChangeType;
  label: string;
  sectionName: string | null;
  beforeText: string | null;
  afterText: string | null;
  editable: boolean;
}

/** Diff complet d'une proposition contre la spec courante. */
export interface SpecProposalDiff {
  proposalId: number;
  baseSpecContent: string;
  baseSpecHash: string;
  hashMatchesCurrent: boolean;
  hunks: SpecDiffHunk[];
}
