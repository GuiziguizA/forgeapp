import {
  ChangeDetectionStrategy,
  Component,
  inject,
  OnDestroy,
  OnInit,
  signal,
} from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { SessionsApiService } from '../../core/services/sessions-api.service';
import { MessagesApiService, SseStream } from '../../core/services/messages-api.service';
import { SpecVersionsApiService } from '../../core/services/spec-versions-api.service';
import { ExportApiService } from '../../core/services/export-api.service';
import { SpecProposalsApiService } from '../../core/services/spec-proposals-api.service';
import { Session } from '../../core/models/session.model';
import { Message } from '../../core/models/message.model';
import { SpecVersion } from '../../core/models/spec-version.model';
import { JiraExportResult } from '../../core/models/jira-export-result.model';
import { ProposalEvent } from '../../core/models/spec-proposal.model';
import { SpecProposalCardComponent } from './spec-proposal-card.component';

@Component({
  selector: 'app-session-detail',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, DatePipe, SpecProposalCardComponent],
  template: `
    <div style="padding: 1rem; font-family: sans-serif; max-width: 900px;">
      <a (click)="router.navigate(['/sessions'])" style="cursor:pointer; color:#0070c0;">← Retour</a>

      @if (loading()) {
        <p>Chargement…</p>
      } @else if (loadError()) {
        <p style="color: red;">{{ loadError() }}</p>
      } @else if (session()) {
        <!-- Header -->
        <div style="display:flex; align-items:center; gap:1rem; margin: 0.75rem 0;">
          <h1 style="margin:0;">{{ session()!.title }}</h1>
          <span
            style="padding: 0.2rem 0.6rem; border-radius: 4px; font-size: 0.85rem;"
            [style.background]="statusColor(session()!.status)"
          >{{ session()!.status }}</span>
        </div>

        <!-- Actions de transition -->
        <div style="display:flex; gap:0.5rem; margin-bottom: 1rem; flex-wrap: wrap;">
          @if (session()!.status === 'Draft') {
            <button (click)="validate()" [disabled]="actionLoading()">Valider la session</button>
          }
          @if (session()!.status === 'Validated') {
            <button (click)="archive()" [disabled]="actionLoading()">Archiver</button>
          }
          <button (click)="router.navigate(['/sessions', session()!.id, 'versions'])">
            Voir les versions ({{ specVersions().length }})
          </button>
          @if (actionError()) {
            <span style="color:red; align-self:center;">{{ actionError() }}</span>
          }
        </div>

        <!-- Export Jira -->
        @if (session()!.status === 'Validated') {
          <div style="margin-bottom: 1rem; display:flex; gap:0.5rem; align-items:center; flex-wrap:wrap;">
            <strong>Export Jira :</strong>
            <input
              type="text"
              placeholder="Clé projet (ex: PROJ)"
              [(ngModel)]="jiraProjectKey"
              style="padding: 0.3rem 0.5rem; min-width: 150px;"
            />
            <button (click)="exportJira()" [disabled]="!jiraProjectKey.trim() || exportLoading()">
              {{ exportLoading() ? 'Export…' : 'Exporter vers Jira' }}
            </button>
            @if (exportError()) {
              <span style="color:red;">{{ exportError() }}</span>
            }
            @if (exportResult()) {
              <span style="color:green;">
                Epic : {{ exportResult()!.epicKey }} —
                {{ exportResult()!.created }} créées, {{ exportResult()!.updated }} mises à jour
                ({{ exportResult()!.taskKeys.length }} tasks)
              </span>
            }
          </div>
        }

        <hr style="margin: 1rem 0;" />

        <!-- Conversation -->
        <h2>Conversation</h2>
        <div style="border: 1px solid #ddd; border-radius: 4px; padding: 0.75rem; min-height: 100px; max-height: 400px; overflow-y: auto; margin-bottom: 0.5rem;">
          @for (msg of messages(); track msg.id) {
            <div style="margin-bottom: 0.75rem;">
              <div style="font-size: 0.8rem; color: #888; display:flex; gap:0.5rem; align-items:center;">
                <span>{{ msg.role }} · {{ msg.createdAt | date: 'dd/MM HH:mm' }}</span>
                @if (msg.role === 'Assistant') {
                  <button
                    type="button"
                    (click)="copyToSpec(msg.content, 'replace')"
                    style="font-size:0.75rem; padding:0.1rem 0.4rem; cursor:pointer;"
                    title="Remplace le contenu actuel de la spec par ce message"
                  >→ Spec (remplacer)</button>
                  <button
                    type="button"
                    (click)="copyToSpec(msg.content, 'append')"
                    style="font-size:0.75rem; padding:0.1rem 0.4rem; cursor:pointer;"
                    title="Ajoute ce message à la fin de la spec actuelle"
                  >→ Spec (ajouter)</button>
                  @if (lastCopiedMessageId() === msg.id) {
                    <span style="color:green; font-size:0.75rem;">copié ✓</span>
                  }
                }
              </div>
              <div [style.color]="msg.role === 'User' ? '#000' : '#0050a0'"
                   style="white-space: pre-wrap;">{{ msg.content }}</div>
            </div>
          }
          @if (streamTokens().length > 0 && !activeProposal()) {
            <div style="margin-bottom: 0.75rem;">
              <div style="font-size: 0.8rem; color: #888;">Assistant · en cours…</div>
              <div style="color: #0050a0; white-space: pre-wrap;">{{ streamTokens().join('') }}</div>
            </div>
          }
          @if (activeProposal()) {
            <app-spec-proposal-card
              [proposal]="activeProposal()!"
              [processing]="proposalProcessing()"
              [errorMsg]="proposalError()"
              (accept)="acceptProposal($event)"
              (reject)="rejectProposal()"
            />
          }
          @if (messages().length === 0 && streamTokens().length === 0 && !activeProposal()) {
            <p style="color: #aaa;">Aucun message.</p>
          }
        </div>

        <!-- Envoi message -->
        <div style="display:flex; gap:0.5rem; margin-bottom: 1.5rem;">
          <textarea
            [(ngModel)]="messageContent"
            [disabled]="session()!.status !== 'Draft' || sendLoading()"
            rows="3"
            style="flex:1; padding: 0.4rem; resize: vertical;"
            placeholder="Votre message…"
          ></textarea>
          <button
            (click)="sendMessage()"
            [disabled]="!messageContent.trim() || session()!.status !== 'Draft' || sendLoading()"
            style="align-self: flex-end;"
          >
            {{ sendLoading() ? 'Envoi…' : 'Envoyer' }}
          </button>
        </div>
        @if (sendError()) {
          <p style="color:red;">{{ sendError() }}</p>
        }

        <hr style="margin: 1rem 0;" />

        <!-- Spec -->
        <h2>Spécification</h2>
        <textarea
          [(ngModel)]="specContent"
          rows="12"
          style="width: 100%; padding: 0.4rem; font-family: monospace; font-size: 0.9rem; resize: vertical;"
          placeholder="Contenu de la spécification…"
        ></textarea>
        <div style="margin-top: 0.5rem; display: flex; gap: 0.5rem; align-items: center;">
          <button (click)="saveSpec()" [disabled]="saveSpecLoading()">
            {{ saveSpecLoading() ? 'Sauvegarde…' : 'Sauvegarder la spec' }}
          </button>
          @if (saveSpecError()) {
            <span style="color:red;">{{ saveSpecError() }}</span>
          }
          @if (saveSpecOk()) {
            <span style="color:green;">Version sauvegardée.</span>
          }
        </div>
      }
    </div>
  `,
})
export class SessionDetailComponent implements OnInit, OnDestroy {
  readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly sessionsApi = inject(SessionsApiService);
  private readonly messagesApi = inject(MessagesApiService);
  private readonly specVersionsApi = inject(SpecVersionsApiService);
  private readonly exportApi = inject(ExportApiService);
  private readonly proposalsApi = inject(SpecProposalsApiService);

  private sessionId = 0;
  private activeSseStream: SseStream | null = null;
  private streamPollHandle: ReturnType<typeof setInterval> | null = null;

  readonly session = signal<Session | null>(null);
  readonly messages = signal<Message[]>([]);
  readonly specVersions = signal<SpecVersion[]>([]);

  readonly loading = signal(true);
  readonly loadError = signal<string | null>(null);

  readonly actionLoading = signal(false);
  readonly actionError = signal<string | null>(null);

  readonly sendLoading = signal(false);
  readonly sendError = signal<string | null>(null);
  readonly streamTokens = signal<string[]>([]);

  readonly saveSpecLoading = signal(false);
  readonly saveSpecError = signal<string | null>(null);
  readonly saveSpecOk = signal(false);

  readonly exportLoading = signal(false);
  readonly exportError = signal<string | null>(null);
  readonly exportResult = signal<JiraExportResult | null>(null);

  readonly lastCopiedMessageId = signal<number | null>(null);

  readonly activeProposal = signal<ProposalEvent | null>(null);
  readonly proposalProcessing = signal(false);
  readonly proposalError = signal<string | null>(null);

  specContent = '';
  messageContent = '';
  jiraProjectKey = '';

  ngOnInit(): void {
    const idStr = this.route.snapshot.paramMap.get('id');
    this.sessionId = idStr ? parseInt(idStr, 10) : 0;
    this.loadAll();
  }

  ngOnDestroy(): void {
    if (this.streamPollHandle !== null) {
      clearInterval(this.streamPollHandle);
      this.streamPollHandle = null;
    }
    this.activeSseStream?.close();
  }

  private loadAll(): void {
    this.loading.set(true);
    this.loadError.set(null);

    let done = 0;
    const check = () => {
      done++;
      if (done === 3) this.loading.set(false);
    };

    this.sessionsApi.get(this.sessionId).subscribe({
      next: (s) => { this.session.set(s); check(); },
      error: () => { this.loadError.set('Session introuvable.'); this.loading.set(false); },
    });

    this.messagesApi.list(this.sessionId).subscribe({
      next: (msgs) => { this.messages.set(msgs); check(); },
      error: () => check(),
    });

    this.specVersionsApi.list(this.sessionId).subscribe({
      next: (versions) => {
        this.specVersions.set(versions);
        if (versions.length > 0) {
          // Charge le contenu de la dernière version dans l'éditeur
          const last = versions.reduce((a, b) => (a.versionNumber > b.versionNumber ? a : b));
          this.specContent = last.content;
        }
        check();
      },
      error: () => check(),
    });
  }

  validate(): void {
    this.actionLoading.set(true);
    this.actionError.set(null);
    this.sessionsApi.validate(this.sessionId).subscribe({
      next: (s) => { this.session.set(s); this.actionLoading.set(false); },
      error: () => { this.actionError.set('Erreur lors de la validation.'); this.actionLoading.set(false); },
    });
  }

  archive(): void {
    this.actionLoading.set(true);
    this.actionError.set(null);
    this.sessionsApi.archive(this.sessionId).subscribe({
      next: (s) => { this.session.set(s); this.actionLoading.set(false); },
      error: () => { this.actionError.set('Erreur lors de l\'archivage.'); this.actionLoading.set(false); },
    });
  }

  sendMessage(): void {
    const content = this.messageContent.trim();
    if (!content) return;

    this.sendLoading.set(true);
    this.sendError.set(null);
    this.streamTokens.set([]);
    this.activeSseStream?.close();

    this.messagesApi.send(this.sessionId, content).subscribe({
      next: (userMsg) => {
        // Ajoute le message user dans la liste
        this.messages.update((prev) => [...prev, userMsg]);
        this.messageContent = '';

        // Ouvre le stream SSE pour la réponse assistant
        const stream = this.messagesApi.streamSse(this.sessionId);
        this.activeSseStream = stream;

        // Surveille l'état du stream via un polling via effect-like pattern
        // On utilise un interval natif pour lire les signaux (hors contexte réactif)
        if (this.streamPollHandle !== null) {
          clearInterval(this.streamPollHandle);
          this.streamPollHandle = null;
        }
        this.streamPollHandle = setInterval(() => {
          this.streamTokens.set([...stream.tokens()]);

          if (stream.isComplete()) {
            clearInterval(this.streamPollHandle!);
            this.streamPollHandle = null;
            this.sendLoading.set(false);
            this.activeSseStream = null;

            if (stream.error()) {
              this.sendError.set(stream.error());
              this.streamTokens.set([]);
              return;
            }

            const proposal = stream.proposal();
            if (proposal) {
              // ADR-013: event:proposal reçu — afficher la card inline (CA1, CA8)
              this.activeProposal.set(proposal);
              this.proposalError.set(null);
              this.streamTokens.set([]);
              // Recharge messages pour persister le payload JSON dans l'historique (CA8)
              this.messagesApi.list(this.sessionId).subscribe({
                next: (msgs) => this.messages.set(msgs),
              });
              return;
            }

            // Réponse texte normale (question CA5) — recharge messages
            this.messagesApi.list(this.sessionId).subscribe({
              next: (msgs) => {
                this.messages.set(msgs);
                this.streamTokens.set([]);
              },
            });
          }
        }, 100);
      },
      error: () => {
        this.sendError.set('Erreur lors de l\'envoi du message.');
        this.sendLoading.set(false);
      },
    });
  }

  saveSpec(): void {
    this.saveSpecLoading.set(true);
    this.saveSpecError.set(null);
    this.saveSpecOk.set(false);
    this.specVersionsApi.save(this.sessionId, this.specContent).subscribe({
      next: (v) => {
        this.specVersions.update((prev) => [...prev, v]);
        this.saveSpecLoading.set(false);
        this.saveSpecOk.set(true);
        setTimeout(() => this.saveSpecOk.set(false), 3000);
      },
      error: () => {
        this.saveSpecError.set('Erreur lors de la sauvegarde.');
        this.saveSpecLoading.set(false);
      },
    });
  }

  exportJira(): void {
    const key = this.jiraProjectKey.trim();
    if (!key) return;
    this.exportLoading.set(true);
    this.exportError.set(null);
    this.exportResult.set(null);
    this.exportApi.exportToJira(this.sessionId, key).subscribe({
      next: (result) => {
        this.exportResult.set(result);
        this.exportLoading.set(false);
      },
      error: () => {
        this.exportError.set('Erreur lors de l\'export Jira.');
        this.exportLoading.set(false);
      },
    });
  }

  acceptProposal(editedOperationsJson: string | null): void {
    const proposal = this.activeProposal();
    if (!proposal) return;

    this.proposalProcessing.set(true);
    this.proposalError.set(null);
    this.proposalsApi.accept(this.sessionId, proposal.proposalId, editedOperationsJson).subscribe({
      next: (result) => {
        // CA2/CA4: la spec est mise à jour avec le diff appliqué (côté backend Session.CurrentSpecContent)
        this.specContent = result.newSpecContent;
        this.activeProposal.set(null);
        this.proposalProcessing.set(false);
      },
      error: (err) => {
        const detail = err?.error?.error ?? err?.message ?? 'Erreur lors de l\'application du diff.';
        this.proposalError.set(detail);
        this.proposalProcessing.set(false);
      },
    });
  }

  rejectProposal(): void {
    const proposal = this.activeProposal();
    if (!proposal) return;

    this.proposalProcessing.set(true);
    this.proposalError.set(null);
    this.proposalsApi.reject(this.sessionId, proposal.proposalId).subscribe({
      next: () => {
        this.activeProposal.set(null);
        this.proposalProcessing.set(false);
      },
      error: (err) => {
        const detail = err?.error?.error ?? err?.message ?? 'Erreur lors du rejet.';
        this.proposalError.set(detail);
        this.proposalProcessing.set(false);
      },
    });
  }

  copyToSpec(content: string, mode: 'replace' | 'append'): void {
    if (mode === 'replace' || !this.specContent.trim()) {
      this.specContent = content;
    } else {
      this.specContent = `${this.specContent.trimEnd()}\n\n${content}`;
    }
    const msg = this.messages().find((m) => m.content === content && m.role === 'Assistant');
    if (msg) {
      this.lastCopiedMessageId.set(msg.id);
      setTimeout(() => {
        if (this.lastCopiedMessageId() === msg.id) {
          this.lastCopiedMessageId.set(null);
        }
      }, 2000);
    }
  }

  statusColor(status: string): string {
    switch (status) {
      case 'Draft': return '#fff3cd';
      case 'Validated': return '#d4edda';
      case 'Archived': return '#e2e3e5';
      default: return '#f8f9fa';
    }
  }
}
