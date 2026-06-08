import { inject, Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { API_BASE_URL } from '../tokens';
import { JiraExportResult } from '../models/jira-export-result.model';

@Injectable({ providedIn: 'root' })
export class ExportApiService {
  private readonly http = inject(HttpClient);
  private readonly base = inject(API_BASE_URL);

  exportToJira(sessionId: number, projectKey: string): Observable<JiraExportResult> {
    return this.http.post<JiraExportResult>(`${this.base}/api/sessions/${sessionId}/export`, {
      projectKey,
    });
  }
}
