import { inject, Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { API_BASE_URL } from '../tokens';
import { SpecVersion } from '../models/spec-version.model';

export interface RestoreSpecVersionResult {
  sessionId: number;
  versionNumber: number;
  currentSpecContent: string;
}

@Injectable({ providedIn: 'root' })
export class SpecVersionsApiService {
  private readonly http = inject(HttpClient);
  private readonly base = inject(API_BASE_URL);

  save(sessionId: number, content: string): Observable<SpecVersion> {
    return this.http.post<SpecVersion>(`${this.base}/api/sessions/${sessionId}/spec-versions`, {
      content,
    });
  }

  list(sessionId: number): Observable<SpecVersion[]> {
    return this.http.get<SpecVersion[]>(`${this.base}/api/sessions/${sessionId}/spec-versions`);
  }

  /** Charge une version comme spec courante de travail (session Draft requise). */
  restore(sessionId: number, versionId: number): Observable<RestoreSpecVersionResult> {
    return this.http.post<RestoreSpecVersionResult>(
      `${this.base}/api/sessions/${sessionId}/spec-versions/${versionId}/restore`,
      null,
    );
  }
}
