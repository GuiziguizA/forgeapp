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
import { ProposalEvent, SpecProposalDiff } from '../../core/models/spec-proposal.model';
import { SpecDiffReviewComponent } from './spec-diff-review.component';
import { MarkdownViewComponent } from '../../shared/markdown-view.component';

@Component({
  selector: 'app-session-detail',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, DatePipe, SpecDiffReviewComponent, MarkdownViewComponent],
  host: { class: 'flex flex-col h-full overflow-hidden' },
  template: `
    @if (loading()) {
      <div class="flex-1 flex items-center justify-center text-on-surface-variant font-body-md text-body-md">
        Chargement…
      </div>
    } @else if (loadError()) {
      <div class="flex-1 flex flex-col items-center justify-center gap-md">
        <p class="text-error font-body-md text-body-md">{{ loadError() }}</p>
        <button
          (click)="router.navigate(['/sessions'])"
          class="px-md h-9 border border-outline-variant/50 hover:bg-surface-container-high text-on-surface rounded-lg font-body-md text-body-md transition-colors"
        >
          ← Retour aux sessions
        </button>
      </div>
    } @else if (session()) {
      <!-- Top bar -->
      <header
        class="h-16 shrink-0 flex items-center justify-between px-lg border-b border-outline-variant/30 bg-surface/70 backdrop-blur-xl"
      >
        <div class="flex items-center gap-md min-w-0">
          <button
            (click)="router.navigate(['/sessions'])"
            class="text-on-surface-variant hover:text-on-surface transition-colors shrink-0"
            title="Retour aux sessions"
          >
            <span class="material-symbols-outlined">arrow_back</span>
          </button>
          <h2 class="font-headline-sm text-headline-sm font-semibold text-on-surface truncate">
            {{ session()!.title }}
          </h2>
          <span
            class="px-sm py-[2px] rounded-sm font-status-badge text-status-badge uppercase tracking-wider shrink-0"
            [class]="statusBadgeClass(session()!.status)"
            >{{ session()!.status }}</span
          >
          <button
            (click)="router.navigate(['/sessions', session()!.id, 'versions'])"
            class="shrink-0 flex items-center gap-xs text-on-surface-variant hover:text-on-surface transition-colors font-code-md text-code-md"
            title="Voir l'historique des versions"
          >
            <span class="material-symbols-outlined text-[16px]">history</span>
            v{{ latestVersion() }} ({{ specVersions().length }})
          </button>
        </div>

        <div class="flex items-center gap-sm shrink-0">
          @if (saveSpecOk()) {
            <span class="text-emerald-400 font-body-md text-body-md flex items-center gap-xs">
              <span class="material-symbols-outlined text-[18px]">check_circle</span> Version sauvegardée
            </span>
          }
          @if (saveSpecError()) {
            <span class="text-error font-body-md text-body-md">{{ saveSpecError() }}</span>
          }
          <button
            (click)="saveSpec()"
            [disabled]="saveSpecLoading() || activeProposal() !== null"
            class="px-md h-9 border border-outline-variant/50 hover:bg-surface-container-high text-on-surface font-body-md text-body-md rounded-lg transition-colors flex items-center gap-xs disabled:opacity-30 disabled:cursor-not-allowed"
          >
            <span class="material-symbols-outlined text-[18px]">save</span>
            {{ saveSpecLoading() ? 'Sauvegarde…' : 'Sauvegarder' }}
          </button>

          @if (session()!.status === 'Draft') {
            <button
              (click)="validate()"
              [disabled]="actionLoading()"
              class="px-md h-9 bg-primary text-on-primary-fixed hover:opacity-90 font-body-md text-body-md font-bold rounded-lg transition-opacity flex items-center gap-xs disabled:opacity-40 disabled:cursor-not-allowed"
            >
              <span class="material-symbols-outlined text-[18px]">verified</span>
              Valider
            </button>
          }
          @if (session()!.status === 'Validated') {
            <button
              (click)="revertToDraft()"
              [disabled]="actionLoading()"
              class="px-md h-9 border border-outline-variant/50 hover:bg-surface-container-high text-on-surface font-body-md text-body-md rounded-lg transition-colors flex items-center gap-xs disabled:opacity-40 disabled:cursor-not-allowed"
              title="Repasser la session en brouillon pour continuer à travailler"
            >
              <span class="material-symbols-outlined text-[18px]">undo</span>
              Dévalider
            </button>
          }
          @if (session()!.status === 'Validated') {
            <button
              (click)="archive()"
              [disabled]="actionLoading()"
              class="px-md h-9 border border-outline-variant/50 hover:bg-surface-container-high text-on-surface font-body-md text-body-md rounded-lg transition-colors flex items-center gap-xs disabled:opacity-40 disabled:cursor-not-allowed"
            >
              <span class="material-symbols-outlined text-[18px]">archive</span>
              Archiver
            </button>
          }
          @if (actionError()) {
            <span class="text-error font-body-md text-body-md">{{ actionError() }}</span>
          }
        </div>
      </header>

      <!-- Barre Export Jira (statut Validated uniquement) -->
      @if (session()!.status === 'Validated') {
        <div
          class="shrink-0 flex items-center gap-sm px-lg py-sm border-b border-outline-variant/30 bg-surface-container-low/50 flex-wrap"
        >
          <span class="font-label-caps text-label-caps text-on-surface-variant">EXPORT JIRA</span>
          <input
            type="text"
            placeholder="Clé projet (ex: PROJ)"
            [(ngModel)]="jiraProjectKey"
            class="bg-surface-container-lowest/50 border border-outline-variant/30 rounded-lg px-md h-8 w-48 font-code-md text-code-md text-on-surface placeholder-on-surface-variant/40 focus:outline-none focus:border-primary/50 transition-all"
          />
          <button
            (click)="exportJira()"
            [disabled]="!jiraProjectKey.trim() || exportLoading()"
            class="px-md h-8 bg-secondary-container text-on-secondary-container font-body-md text-body-md rounded-lg hover:opacity-90 transition-opacity flex items-center gap-xs disabled:opacity-40 disabled:cursor-not-allowed"
          >
            <span class="material-symbols-outlined text-[16px]">share</span>
            {{ exportLoading() ? 'Export…' : 'Exporter vers Jira' }}
          </button>
          @if (exportError()) {
            <span class="text-error font-body-md text-body-md">{{ exportError() }}</span>
          }
          @if (exportResult()) {
            <span class="text-emerald-400 font-body-md text-body-md">
              Epic {{ exportResult()!.epicKey }} — {{ exportResult()!.created }} créées,
              {{ exportResult()!.updated }} maj ({{ exportResult()!.taskKeys.length }} tasks)
            </span>
          }
        </div>
      }

      <!-- Split chat / spec -->
      <div class="flex-1 flex overflow-hidden">
        <!-- Panneau gauche : conversation (40%) -->
        <section class="w-2/5 shrink-0 border-r border-outline-variant/30 flex flex-col h-full bg-surface-container-lowest">
          <div class="flex-1 overflow-y-auto custom-scrollbar p-md space-y-lg">
            @for (msg of messages(); track msg.id) {
              @if (msg.role === 'User') {
                <!-- Message utilisateur -->
                <div class="flex gap-md justify-end">
                  <div class="flex flex-col items-end gap-xs max-w-[85%]">
                    <div class="flex items-baseline gap-sm flex-row-reverse">
                      <span class="font-label-caps text-label-caps text-on-surface-variant">USER</span>
                      <span class="text-[10px] text-on-surface-variant/50">{{ msg.createdAt | date: 'dd/MM HH:mm' }}</span>
                    </div>
                    <div class="bg-surface-container-high p-md rounded-xl text-on-surface font-body-md text-body-md leading-relaxed whitespace-pre-wrap">{{ msg.content }}</div>
                  </div>
                  <div class="w-8 h-8 rounded-sm bg-outline-variant/30 flex items-center justify-center shrink-0">
                    <span class="material-symbols-outlined text-on-surface-variant text-[20px]">person</span>
                  </div>
                </div>
              } @else {
                <!-- Message assistant -->
                <div class="flex gap-md">
                  <div class="w-8 h-8 rounded-sm bg-primary/20 border border-primary/30 flex items-center justify-center shrink-0">
                    <span class="material-symbols-outlined symbol-fill text-primary text-[20px]">smart_toy</span>
                  </div>
                  <div class="space-y-xs min-w-0 flex-1">
                    <div class="flex items-center gap-sm flex-wrap">
                      <span class="font-label-caps text-label-caps text-primary">ASSISTANT</span>
                      <span class="text-[10px] text-on-surface-variant/50">{{ msg.createdAt | date: 'dd/MM HH:mm' }}</span>
                    </div>
                    <div class="bg-surface-container-low border border-outline-variant/20 p-md rounded-xl text-on-surface font-body-md text-body-md leading-relaxed whitespace-pre-wrap">{{ msg.content }}</div>
                  </div>
                </div>
              }
            }

            @if (streamTokens().length > 0 && !activeProposal()) {
              <!-- Réponse assistant en cours de streaming -->
              <div class="flex gap-md">
                <div class="w-8 h-8 rounded-sm bg-primary/20 border border-primary/30 flex items-center justify-center shrink-0">
                  <span class="material-symbols-outlined symbol-fill text-primary text-[20px]">smart_toy</span>
                </div>
                <div class="space-y-xs flex-1 min-w-0">
                  <div class="flex items-baseline gap-sm">
                    <span class="font-label-caps text-label-caps text-primary">ASSISTANT</span>
                    <span class="text-[10px] text-on-surface-variant/50">en cours…</span>
                  </div>
                  <div class="bg-surface-container-low border-l-2 border-primary p-md rounded-r-xl rounded-bl-xl text-on-surface font-body-md text-body-md leading-relaxed whitespace-pre-wrap">{{ streamTokens().join('') }}<div class="mt-sm flex gap-1 streaming-dots"><span class="w-1.5 h-1.5 rounded-full bg-primary inline-block"></span><span class="w-1.5 h-1.5 rounded-full bg-primary inline-block"></span><span class="w-1.5 h-1.5 rounded-full bg-primary inline-block"></span></div></div>
                </div>
              </div>
            }

            @if (activeProposal()) {
              <div class="border border-dashed border-primary/40 rounded-xl p-md bg-primary/5 text-primary font-body-md text-body-md flex items-start gap-sm">
                <span class="material-symbols-outlined text-[20px]">rate_review</span>
                <span>Proposition reçue — gardez ou supprimez chaque changement dans le panneau <strong>Spécification</strong> (vert = ajout, rouge = suppression).</span>
              </div>
            }

            @if (messages().length === 0 && streamTokens().length === 0 && !activeProposal()) {
              <div class="h-full flex flex-col items-center justify-center text-center text-on-surface-variant/50 gap-sm">
                <span class="material-symbols-outlined text-4xl">forum</span>
                <p class="font-body-md text-body-md">Aucun message. Démarrez la conversation ci-dessous.</p>
              </div>
            }
          </div>

          <!-- Saisie de message -->
          <div class="p-md border-t border-outline-variant/30 bg-surface-container-lowest">
            <div class="relative">
              <textarea
                [(ngModel)]="messageContent"
                [disabled]="session()!.status !== 'Draft' || sendLoading()"
                rows="3"
                class="w-full bg-surface-container-low border border-outline-variant/30 rounded-xl p-md pr-28 text-on-surface font-body-md text-body-md placeholder-on-surface-variant/30 focus:outline-none focus:border-primary/50 transition-all resize-none disabled:opacity-50"
                placeholder="Votre message… (ex: « Ajoute une section rate limiting »)"
              ></textarea>
              <button
                (click)="sendMessage()"
                [disabled]="!messageContent.trim() || session()!.status !== 'Draft' || sendLoading()"
                [class.opacity-40]="!sendLoading() && (!messageContent.trim() || session()!.status !== 'Draft')"
                class="absolute bottom-md right-md px-md h-9 bg-primary text-on-primary-fixed font-body-md text-body-md font-bold rounded-lg hover:bg-primary-container transition-colors disabled:cursor-not-allowed flex items-center gap-xs"
              >
                @if (sendLoading()) {
                  <svg class="hammer-strike" width="16" height="16" viewBox="0 0 24 24" fill="currentColor" aria-hidden="true">
                    <path d="M13.7 3.3a1 1 0 0 1 1.4 0l5.6 5.6a1 1 0 0 1 0 1.4l-2.1 2.1a1 1 0 0 1-1.4 0l-1.8-1.8-2.9 2.9 5.8 5.8a1.5 1.5 0 0 1-2.1 2.1l-5.8-5.8-1.5 1.5a1 1 0 0 1-1.4 0l-1.4-1.4a1 1 0 0 1 0-1.4l6.4-6.4-1.8-1.8a1 1 0 0 1 0-1.4z"/>
                  </svg>
                  <span>Forge…</span>
                } @else {
                  Envoyer
                }
              </button>
              @if (sendLoading()) {
                <div class="absolute right-md top-full mt-sm flex justify-center" style="width:16px">
                  <svg class="hammer-bounce-spin text-primary" width="16" height="16" viewBox="0 0 24 24" fill="currentColor" aria-hidden="true">
                    <path d="M13.7 3.3a1 1 0 0 1 1.4 0l5.6 5.6a1 1 0 0 1 0 1.4l-2.1 2.1a1 1 0 0 1-1.4 0l-1.8-1.8-2.9 2.9 5.8 5.8a1.5 1.5 0 0 1-2.1 2.1l-5.8-5.8-1.5 1.5a1 1 0 0 1-1.4 0l-1.4-1.4a1 1 0 0 1 0-1.4l6.4-6.4-1.8-1.8a1 1 0 0 1 0-1.4z"/>
                  </svg>
                </div>
              }
            </div>
            @if (sendError()) {
              <p class="text-error font-body-md text-body-md mt-sm">{{ sendError() }}</p>
            }
            @if (session()!.status !== 'Draft') {
              <p class="text-on-surface-variant/50 font-body-md text-body-md mt-sm">
                La conversation est en lecture seule (session {{ session()!.status }}).
              </p>
            }
          </div>
        </section>

        <!-- Panneau droit : spécification (60%) -->
        <section class="flex-1 min-w-0 flex flex-col h-full bg-background">
          <div class="h-10 shrink-0 border-b border-outline-variant/30 flex items-center px-md gap-md bg-surface-container-low/50">
            <span class="text-[11px] font-label-caps text-on-surface-variant font-bold tracking-widest">SPEC.MD</span>
            <div class="h-4 w-px bg-outline-variant/30"></div>
            <div class="flex items-center gap-sm" title="Version de la spec sur laquelle vous travaillez">
              <span class="material-symbols-outlined text-[16px] text-on-surface-variant/50">history</span>
              <span
                class="text-[11px] font-code-md px-xs py-[1px] rounded"
                [class]="workingOnSavedVersion()
                  ? 'text-emerald-400 bg-emerald-500/10 border border-emerald-500/20'
                  : 'text-amber-300 bg-amber-400/10 border border-amber-400/20'"
                >{{ workingVersionLabel() }}</span
              >
            </div>
            @if (!activeProposal()) {
              <div class="ml-auto flex items-center rounded-lg border border-outline-variant/30 overflow-hidden">
                <button
                  type="button"
                  (click)="specEditing.set(false)"
                  class="px-sm h-6 text-[11px] font-label-caps transition-colors"
                  [class]="!specEditing() ? 'bg-surface-container-high text-on-surface' : 'text-on-surface-variant/60 hover:text-on-surface'"
                >Aperçu</button>
                <button
                  type="button"
                  (click)="specEditing.set(true)"
                  class="px-sm h-6 text-[11px] font-label-caps transition-colors border-l border-outline-variant/30"
                  [class]="specEditing() ? 'bg-surface-container-high text-on-surface' : 'text-on-surface-variant/60 hover:text-on-surface'"
                >Éditer</button>
              </div>
            }
          </div>

          <div class="flex-1 overflow-y-auto custom-scrollbar p-md">
            @if (activeProposal() && activeDiff()) {
              <!-- Mode revue merge-request -->
              <app-spec-diff-review
                [diff]="activeDiff()!"
                [operationsJson]="activeProposal()!.operationsJson"
                [processing]="proposalProcessing()"
                [errorMsg]="proposalError()"
                (accept)="acceptProposal($event)"
                (reject)="rejectProposal()"
              />
            } @else if (activeProposal() && !activeDiff()) {
              <p class="text-on-surface-variant font-body-md text-body-md">Calcul du diff…</p>
            } @else if (specEditing()) {
              <textarea
                [(ngModel)]="specContent"
                class="w-full h-full min-h-[400px] bg-surface-container-lowest border border-outline-variant/20 rounded-lg p-md text-on-surface font-code-md text-code-md placeholder-on-surface-variant/30 focus:outline-none focus:border-primary/40 transition-all resize-none custom-scrollbar"
                placeholder="Contenu de la spécification… (Markdown)"
              ></textarea>
            } @else if (specContent.trim()) {
              <app-markdown-view [content]="specContent" />
            } @else {
              <div class="h-full flex flex-col items-center justify-center text-center text-on-surface-variant/50 gap-sm">
                <span class="material-symbols-outlined text-4xl">description</span>
                <p class="font-body-md text-body-md">Spec vide. Demandez une première section dans le chat.</p>
              </div>
            }
          </div>
        </section>
      </div>
    }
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

  /** false = aperçu Markdown rendu (défaut), true = édition textarea. */
  readonly specEditing = signal(false);

  readonly activeProposal = signal<ProposalEvent | null>(null);
  readonly activeDiff = signal<SpecProposalDiff | null>(null);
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

  /** Numéro de la dernière version de spec (0 si aucune). */
  latestVersion(): number {
    const versions = this.specVersions();
    return versions.length > 0 ? Math.max(...versions.map((v) => v.versionNumber)) : 0;
  }

  /** Version dont le contenu correspond exactement à la spec courante (null si édité/non sauvegardé). */
  private matchedVersion() {
    return this.specVersions().find((v) => v.content === this.specContent) ?? null;
  }

  /** true si la spec courante correspond à une version sauvegardée (sinon brouillon modifié). */
  workingOnSavedVersion(): boolean {
    return this.matchedVersion() !== null;
  }

  /** Libellé de la version de travail : « v3 », « modifié » ou « non sauvegardé ». */
  workingVersionLabel(): string {
    const match = this.matchedVersion();
    if (match) return `v${match.versionNumber}`;
    return this.specVersions().length > 0 ? 'modifié' : 'non sauvegardé';
  }

  statusBadgeClass(status: string): string {
    switch (status) {
      case 'Validated':
        return 'border border-emerald-500/30 text-emerald-400 bg-emerald-500/10';
      case 'Archived':
        return 'border border-dashed border-outline-variant text-on-surface-variant';
      default:
        return 'border border-outline-variant text-on-surface-variant bg-surface-container-highest/20';
    }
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
      next: (s) => {
        this.session.set(s);
        // Le contenu courant fait foi (reflète les propositions appliquées, même non sauvegardées).
        if (s.currentSpecContent != null) {
          this.specContent = s.currentSpecContent;
        }
        check();
      },
      error: () => { this.loadError.set('Session introuvable.'); this.loading.set(false); },
    });

    this.messagesApi.list(this.sessionId).subscribe({
      next: (msgs) => { this.messages.set(msgs); check(); },
      error: () => check(),
    });

    this.specVersionsApi.list(this.sessionId).subscribe({
      next: (versions) => {
        this.specVersions.set(versions);
        // Repli sur la dernière version sauvegardée seulement si aucun contenu courant.
        if (!this.specContent.trim() && versions.length > 0) {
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

  revertToDraft(): void {
    this.actionLoading.set(true);
    this.actionError.set(null);
    this.sessionsApi.revertToDraft(this.sessionId).subscribe({
      next: (s) => { this.session.set(s); this.actionLoading.set(false); },
      error: () => { this.actionError.set('Erreur lors de la dévalidation.'); this.actionLoading.set(false); },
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
              // ADR-013: event:proposal reçu — charger le diff et basculer la spec en mode revue (CA1, CA8)
              this.activeProposal.set(proposal);
              this.activeDiff.set(null);
              this.proposalError.set(null);
              this.streamTokens.set([]);
              this.loadProposalDiff(proposal.proposalId);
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

  private loadProposalDiff(proposalId: number): void {
    this.proposalsApi.diff(this.sessionId, proposalId).subscribe({
      next: (diff) => this.activeDiff.set(diff),
      error: () => this.proposalError.set('Erreur lors du calcul du diff.'),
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
        this.activeDiff.set(null);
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
        this.activeDiff.set(null);
        this.proposalProcessing.set(false);
      },
      error: (err) => {
        const detail = err?.error?.error ?? err?.message ?? 'Erreur lors du rejet.';
        this.proposalError.set(detail);
        this.proposalProcessing.set(false);
      },
    });
  }

}
