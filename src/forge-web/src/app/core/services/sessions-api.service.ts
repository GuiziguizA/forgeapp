import { inject, Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { API_BASE_URL } from '../tokens';
import { Session, CreateSessionPayload } from '../models/session.model';
import { PagedResult } from '../models/paged-result.model';

@Injectable({ providedIn: 'root' })
export class SessionsApiService {
  private readonly http = inject(HttpClient);
  private readonly base = inject(API_BASE_URL);

  create(payload: CreateSessionPayload): Observable<Session> {
    return this.http.post<Session>(`${this.base}/api/sessions`, payload);
  }

  list(page = 1, pageSize = 10, includeArchived = false): Observable<PagedResult<Session>> {
    return this.http.get<PagedResult<Session>>(`${this.base}/api/sessions`, {
      params: { page, pageSize, includeArchived },
    });
  }

  get(id: number): Observable<Session> {
    return this.http.get<Session>(`${this.base}/api/sessions/${id}`);
  }

  validate(id: number): Observable<Session> {
    return this.http.patch<Session>(`${this.base}/api/sessions/${id}/validate`, null);
  }

  archive(id: number): Observable<Session> {
    return this.http.patch<Session>(`${this.base}/api/sessions/${id}/archive`, null);
  }

  /** Dévalide une session (Validated/Archived → Draft) pour reprendre le travail. */
  revertToDraft(id: number): Observable<Session> {
    return this.http.patch<Session>(`${this.base}/api/sessions/${id}/revert-to-draft`, null);
  }
}
