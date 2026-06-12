import { inject, Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { API_BASE_URL } from '../tokens';
import { ApplySpecProposalResult, SpecProposal, SpecProposalDiff } from '../models/spec-proposal.model';

@Injectable({ providedIn: 'root' })
export class SpecProposalsApiService {
  private readonly http = inject(HttpClient);
  private readonly base = inject(API_BASE_URL);

  list(sessionId: number): Observable<SpecProposal[]> {
    return this.http.get<SpecProposal[]>(`${this.base}/api/sessions/${sessionId}/spec-proposals`);
  }

  accept(sessionId: number, proposalId: number, editedOperationsJson: string | null = null): Observable<ApplySpecProposalResult> {
    return this.http.post<ApplySpecProposalResult>(
      `${this.base}/api/sessions/${sessionId}/spec-proposals/${proposalId}/accept`,
      { editedOperationsJson },
    );
  }

  reject(sessionId: number, proposalId: number): Observable<void> {
    return this.http.post<void>(
      `${this.base}/api/sessions/${sessionId}/spec-proposals/${proposalId}/reject`,
      null,
    );
  }

  diff(sessionId: number, proposalId: number): Observable<SpecProposalDiff> {
    return this.http.get<SpecProposalDiff>(
      `${this.base}/api/sessions/${sessionId}/spec-proposals/${proposalId}/diff`,
    );
  }
}
