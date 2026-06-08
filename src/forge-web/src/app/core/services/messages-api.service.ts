import { inject, Injectable, signal, WritableSignal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { API_BASE_URL } from '../tokens';
import { Message } from '../models/message.model';
import { ProposalEvent } from '../models/spec-proposal.model';

export interface SseStream {
  tokens: WritableSignal<string[]>;
  isComplete: WritableSignal<boolean>;
  error: WritableSignal<string | null>;
  proposal: WritableSignal<ProposalEvent | null>;
  close: () => void;
}

@Injectable({ providedIn: 'root' })
export class MessagesApiService {
  private readonly http = inject(HttpClient);
  private readonly base = inject(API_BASE_URL);

  send(sessionId: number, content: string): Observable<Message> {
    return this.http.post<Message>(`${this.base}/api/sessions/${sessionId}/messages`, { content });
  }

  list(sessionId: number): Observable<Message[]> {
    return this.http.get<Message[]>(`${this.base}/api/sessions/${sessionId}/messages`);
  }

  // SSE streaming — EventSource natif (GET, compatible avec le backend ASP.NET Core)
  // Le backend émet :
  //   data: <token>\n\n           pour chaque token
  //   event: complete\ndata: ...\n\n  quand terminé
  //   event: error\ndata: ...\n\n    en cas d'erreur
  streamSse(sessionId: number): SseStream {
    const tokens = signal<string[]>([]);
    const isComplete = signal(false);
    const error = signal<string | null>(null);
    const proposal = signal<ProposalEvent | null>(null);

    const url = `${this.base}/api/sessions/${sessionId}/messages/stream`;
    const source = new EventSource(url);

    source.onmessage = (e) => {
      tokens.update((prev) => [...prev, e.data]);
    };

    source.addEventListener('complete', () => {
      isComplete.set(true);
      source.close();
    });

    // ADR-013: 4e type d'event SSE — proposition JSON-ops détectée par le backend
    source.addEventListener('proposal', (e: Event) => {
      const messageEvent = e as MessageEvent;
      try {
        const parsed = JSON.parse(messageEvent.data) as ProposalEvent;
        proposal.set(parsed);
      } catch {
        error.set('Proposition JSON malformée reçue du backend');
      }
      isComplete.set(true);
      source.close();
    });

    source.addEventListener('error', (e: Event) => {
      const messageEvent = e as MessageEvent;
      try {
        const parsed = JSON.parse(messageEvent.data ?? '{}');
        error.set(parsed.message ?? 'Erreur SSE inconnue');
      } catch {
        error.set('Erreur SSE inconnue');
      }
      isComplete.set(true);
      source.close();
    });

    source.onerror = () => {
      // Déclenché aussi à la fermeture normale du flux côté serveur
      if (!isComplete()) {
        isComplete.set(true);
      }
      source.close();
    };

    return {
      tokens,
      isComplete,
      error,
      proposal,
      close: () => source.close(),
    };
  }
}
