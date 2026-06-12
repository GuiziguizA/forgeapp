import {
  ChangeDetectionStrategy,
  Component,
  inject,
  OnInit,
  signal,
} from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { DatePipe } from '@angular/common';
import { SpecVersionsApiService } from '../../core/services/spec-versions-api.service';
import { SessionsApiService } from '../../core/services/sessions-api.service';
import { SpecVersion } from '../../core/models/spec-version.model';
import { Session } from '../../core/models/session.model';
import { MarkdownViewComponent } from '../../shared/markdown-view.component';

@Component({
  selector: 'app-spec-versions',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, MarkdownViewComponent],
  host: { class: 'flex flex-col h-full overflow-hidden' },
  template: `
    @if (loading()) {
      <div class="flex-1 flex items-center justify-center text-on-surface-variant font-body-md text-body-md">
        Chargement…
      </div>
    } @else if (loadError()) {
      <div class="flex-1 flex items-center justify-center text-error font-body-md text-body-md">
        {{ loadError() }}
      </div>
    } @else {
      <header
        class="h-16 shrink-0 flex items-center gap-md px-lg border-b border-outline-variant/30 bg-surface/70 backdrop-blur-xl"
      >
        <button
          (click)="router.navigate(['/sessions', sessionId])"
          class="text-on-surface-variant hover:text-on-surface transition-colors"
          title="Retour à la session"
        >
          <span class="material-symbols-outlined">arrow_back</span>
        </button>
        <h2 class="font-headline-sm text-headline-sm font-semibold text-on-surface">
          Versions de la spécification
        </h2>
      </header>

      <div class="flex-1 flex overflow-hidden">
        <!-- Liste des versions -->
        <aside class="w-64 shrink-0 border-r border-outline-variant/30 overflow-y-auto custom-scrollbar p-sm bg-surface-container-lowest">
          @for (v of versions(); track v.id) {
            <button
              type="button"
              (click)="selectedVersion.set(v)"
              class="w-full text-left px-md py-sm rounded-lg mb-xs border-l-2 transition-colors"
              [class]="
                selectedVersion()?.id === v.id
                  ? 'bg-primary-container/20 border-primary text-primary'
                  : 'border-transparent text-on-surface-variant hover:bg-surface-container-high'
              "
            >
              <div class="font-medium font-body-md text-body-md">v{{ v.versionNumber }}</div>
              <div class="font-code-md text-code-md text-on-surface-variant/60">
                {{ v.createdAt | date: 'dd/MM/yyyy HH:mm' }}
              </div>
            </button>
          } @empty {
            <p class="text-on-surface-variant/50 font-body-md text-body-md p-md">Aucune version.</p>
          }
        </aside>

        <!-- Contenu de la version sélectionnée -->
        <section class="flex-1 min-w-0 flex flex-col p-md bg-background">
          @if (selectedVersion()) {
            <div class="flex items-center gap-md mb-sm flex-wrap">
              <h3 class="font-headline-sm text-headline-sm text-on-surface">
                Version {{ selectedVersion()!.versionNumber }}
              </h3>
              <button
                type="button"
                (click)="restore(selectedVersion()!)"
                [disabled]="restoreLoading() || session()?.status !== 'Draft'"
                class="px-md h-8 bg-primary text-on-primary-fixed font-body-md text-body-md font-bold rounded-lg hover:opacity-90 transition-opacity flex items-center gap-xs disabled:opacity-40 disabled:cursor-not-allowed"
                title="Reprendre le travail à partir de cette version"
              >
                <span class="material-symbols-outlined text-[16px]">history</span>
                {{ restoreLoading() ? 'Chargement…' : 'Charger cette version' }}
              </button>
              @if (session() && session()!.status !== 'Draft') {
                <span class="text-on-surface-variant/60 font-body-md text-body-md">
                  Dévalidez la session pour pouvoir charger une version.
                </span>
              }
              @if (restoreError()) {
                <span class="text-error font-body-md text-body-md">{{ restoreError() }}</span>
              }
            </div>
            <div class="flex-1 w-full overflow-y-auto custom-scrollbar bg-surface-container-lowest border border-outline-variant/20 rounded-lg p-md">
              <app-markdown-view [content]="selectedVersion()!.content" />
            </div>
          } @else {
            <div class="flex-1 flex items-center justify-center text-on-surface-variant/50 font-body-md text-body-md">
              Sélectionnez une version à gauche.
            </div>
          }
        </section>
      </div>
    }
  `,
})
export class SpecVersionsComponent implements OnInit {
  readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly specVersionsApi = inject(SpecVersionsApiService);
  private readonly sessionsApi = inject(SessionsApiService);

  sessionId = 0;

  readonly versions = signal<SpecVersion[]>([]);
  readonly selectedVersion = signal<SpecVersion | null>(null);
  readonly session = signal<Session | null>(null);
  readonly loading = signal(true);
  readonly loadError = signal<string | null>(null);
  readonly restoreLoading = signal(false);
  readonly restoreError = signal<string | null>(null);

  ngOnInit(): void {
    const idStr = this.route.snapshot.paramMap.get('id');
    this.sessionId = idStr ? parseInt(idStr, 10) : 0;

    this.sessionsApi.get(this.sessionId).subscribe({
      next: (s) => this.session.set(s),
    });

    this.specVersionsApi.list(this.sessionId).subscribe({
      next: (versions) => {
        this.versions.set(versions);
        if (versions.length > 0) {
          const last = versions.reduce((a, b) => (a.versionNumber > b.versionNumber ? a : b));
          this.selectedVersion.set(last);
        }
        this.loading.set(false);
      },
      error: () => {
        this.loadError.set('Erreur lors du chargement des versions.');
        this.loading.set(false);
      },
    });
  }

  /** Charge la version sélectionnée comme spec courante puis revient à la session pour travailler. */
  restore(version: SpecVersion): void {
    this.restoreLoading.set(true);
    this.restoreError.set(null);
    this.specVersionsApi.restore(this.sessionId, version.id).subscribe({
      next: () => {
        this.restoreLoading.set(false);
        this.router.navigate(['/sessions', this.sessionId]);
      },
      error: (err) => {
        const detail = err?.error?.error ?? 'Erreur lors du chargement de la version.';
        this.restoreError.set(detail);
        this.restoreLoading.set(false);
      },
    });
  }
}
