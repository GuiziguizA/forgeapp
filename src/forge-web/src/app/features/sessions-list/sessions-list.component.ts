import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { DatePipe } from '@angular/common';
import { ActivatedRoute, Router } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { SessionsApiService } from '../../core/services/sessions-api.service';
import { Session, SessionStatus } from '../../core/models/session.model';
import { PagedResult } from '../../core/models/paged-result.model';

type FilterMode = 'all' | 'Draft' | 'Validated' | 'Archived';

@Component({
  selector: 'app-sessions-list',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, DatePipe],
  host: { class: 'flex flex-col h-full overflow-hidden' },
  template: `
    <!-- Top bar : création d'une session -->
    <header
      class="h-16 shrink-0 flex items-center justify-end gap-sm px-lg border-b border-outline-variant/30 bg-surface/70 backdrop-blur-xl"
    >
      @if (createError()) {
        <span class="text-error font-body-md text-body-md">{{ createError() }}</span>
      }
      <input
        type="text"
        placeholder="Titre de la nouvelle session…"
        [(ngModel)]="newTitle"
        (keyup.enter)="createSession()"
        class="bg-surface-container-lowest/50 border border-outline-variant/30 rounded-lg px-md h-9 w-72 font-body-md text-body-md text-on-surface placeholder-on-surface-variant/40 focus:outline-none focus:border-primary/50 focus:ring-1 focus:ring-primary/20 transition-all"
      />
      <button
        (click)="createSession()"
        [disabled]="!newTitle.trim() || creating()"
        class="bg-primary text-on-primary font-body-md text-body-md font-medium px-md h-9 rounded-lg flex items-center gap-xs hover:brightness-110 active:scale-95 transition-all disabled:opacity-40 disabled:cursor-not-allowed disabled:active:scale-100"
      >
        <span class="material-symbols-outlined text-[18px]">add</span>
        {{ creating() ? 'Création…' : 'New Session' }}
      </button>
    </header>

    <!-- Contenu scrollable -->
    <div class="flex-1 overflow-y-auto custom-scrollbar p-lg">
      <!-- En-tête de page -->
      <div class="mb-xl">
        <h2 class="font-display-lg text-display-lg text-on-surface">{{ headingFor(filter()) }}</h2>
        <p class="font-body-lg text-body-lg text-on-surface-variant">
          Manage and audit your product specification pipelines.
        </p>
      </div>

      @if (loading()) {
        <p class="text-on-surface-variant font-body-md text-body-md">Chargement…</p>
      } @else if (loadError()) {
        <p class="text-error font-body-md text-body-md">{{ loadError() }}</p>
      } @else {
        <div class="rounded-xl overflow-hidden border border-outline-variant/20 bg-surface-container-lowest shadow-2xl">
          <table class="w-full text-left border-collapse">
            <thead>
              <tr class="bg-surface-container-low border-b border-outline-variant/30">
                <th class="px-lg py-md font-label-caps text-label-caps text-on-surface-variant">SESSION TITLE</th>
                <th class="px-lg py-md font-label-caps text-label-caps text-on-surface-variant">LAST UPDATED</th>
                <th class="px-lg py-md font-label-caps text-label-caps text-on-surface-variant">STATUS</th>
                <th class="px-lg py-md font-label-caps text-label-caps text-on-surface-variant text-right">ACTIONS</th>
              </tr>
            </thead>
            <tbody class="font-body-md text-body-md divide-y divide-outline-variant/10">
              @for (session of filteredSessions(); track session.id) {
                <tr
                  (click)="goToSession(session.id)"
                  class="cursor-pointer hover:bg-primary-container/10 transition-colors"
                >
                  <td class="px-lg py-md">
                    <div class="flex items-center gap-sm">
                      <span
                        class="material-symbols-outlined text-[20px]"
                        [class]="rowIconClass(session.status)"
                        >{{ rowIcon(session.status) }}</span
                      >
                      <span
                        class="font-medium text-on-surface"
                        [class.opacity-40]="session.status === 'Archived'"
                        >{{ session.title }}</span
                      >
                    </div>
                  </td>
                  <td
                    class="px-lg py-md text-on-surface-variant font-code-md text-code-md"
                    [class.opacity-40]="session.status === 'Archived'"
                  >
                    {{ session.updatedAt | date: 'yyyy-MM-dd HH:mm' }}
                  </td>
                  <td class="px-lg py-md">
                    <span
                      class="px-sm py-1 rounded font-status-badge text-status-badge uppercase tracking-wider"
                      [class]="statusBadgeClass(session.status)"
                      >{{ session.status }}</span
                    >
                  </td>
                  <td class="px-lg py-md text-right">
                    <button
                      type="button"
                      (click)="$event.stopPropagation(); goToSession(session.id)"
                      class="p-xs text-on-surface-variant hover:text-primary transition-colors"
                      title="Ouvrir la session"
                    >
                      <span class="material-symbols-outlined text-[20px]">arrow_forward</span>
                    </button>
                  </td>
                </tr>
              } @empty {
                <tr>
                  <td colspan="4" class="px-lg py-lg text-center text-on-surface-variant/60 font-body-md text-body-md">
                    Aucune session.
                  </td>
                </tr>
              }
            </tbody>
          </table>

          <!-- Pagination -->
          <div
            class="px-lg py-md bg-surface-container-low flex justify-between items-center border-t border-outline-variant/30"
          >
            <p class="font-label-caps text-label-caps text-on-surface-variant">
              SHOWING {{ filteredSessions().length }} OF {{ totalCount() }} SESSIONS
            </p>
            <div class="flex gap-xs items-center">
              <button
                (click)="prevPage()"
                [disabled]="currentPage() <= 1"
                class="p-xs border border-outline-variant/30 rounded hover:bg-surface-container-high disabled:opacity-30 disabled:cursor-not-allowed text-on-surface-variant transition-colors"
                aria-label="Page précédente"
              >
                <span class="material-symbols-outlined text-[20px]">chevron_left</span>
              </button>
              <span class="font-label-caps text-label-caps text-on-surface-variant px-xs">
                {{ currentPage() }} / {{ totalPages() }}
              </span>
              <button
                (click)="nextPage()"
                [disabled]="currentPage() >= totalPages()"
                class="p-xs border border-outline-variant/30 rounded hover:bg-surface-container-high disabled:opacity-30 disabled:cursor-not-allowed text-on-surface-variant transition-colors"
                aria-label="Page suivante"
              >
                <span class="material-symbols-outlined text-[20px]">chevron_right</span>
              </button>
            </div>
          </div>
        </div>
      }
    </div>
  `,
})
export class SessionsListComponent {
  private readonly sessionsApi = inject(SessionsApiService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  readonly sessions = signal<Session[]>([]);
  readonly currentPage = signal(1);
  readonly totalPages = signal(1);
  readonly totalCount = signal(0);
  readonly loading = signal(false);
  readonly loadError = signal<string | null>(null);
  readonly filter = signal<FilterMode>('all');

  readonly creating = signal(false);
  readonly createError = signal<string | null>(null);
  newTitle = '';

  private firstLoad = true;

  // Filtre côté client sur la page chargée.
  // Les statuts non-archivés (all/Draft/Validated) partagent le même jeu de données
  // (includeArchived=false) ; seul le passage vers/depuis "Archived" recharge le serveur.
  readonly filteredSessions = computed(() => {
    const f = this.filter();
    const list = this.sessions();
    if (f === 'all') return list;
    return list.filter((s) => s.status === f);
  });

  constructor() {
    // Le filtre est piloté par le query param `status` (liens de la sidebar).
    this.route.queryParamMap.pipe(takeUntilDestroyed()).subscribe((params) => {
      const status = params.get('status');
      const next: FilterMode =
        status === 'Draft' || status === 'Validated' || status === 'Archived' ? status : 'all';
      const archivedChanged = (this.filter() === 'Archived') !== (next === 'Archived');
      this.filter.set(next);
      if (this.firstLoad || archivedChanged) {
        this.firstLoad = false;
        this.loadPage(1);
      }
    });
  }

  loadPage(page: number): void {
    this.loading.set(true);
    this.loadError.set(null);
    const includeArchived = this.filter() === 'Archived';
    this.sessionsApi.list(page, 10, includeArchived).subscribe({
      next: (result: PagedResult<Session>) => {
        this.sessions.set(result.items);
        this.currentPage.set(result.page);
        this.totalPages.set(result.totalPages);
        this.totalCount.set(result.totalCount);
        this.loading.set(false);
      },
      error: () => {
        this.loadError.set('Erreur lors du chargement des sessions.');
        this.loading.set(false);
      },
    });
  }

  prevPage(): void {
    if (this.currentPage() > 1) this.loadPage(this.currentPage() - 1);
  }

  nextPage(): void {
    if (this.currentPage() < this.totalPages()) this.loadPage(this.currentPage() + 1);
  }

  createSession(): void {
    const title = this.newTitle.trim();
    if (!title) return;
    this.creating.set(true);
    this.createError.set(null);
    this.sessionsApi.create({ title }).subscribe({
      next: (session: Session) => {
        this.creating.set(false);
        this.newTitle = '';
        this.router.navigate(['/sessions', session.id]);
      },
      error: () => {
        this.createError.set('Erreur lors de la création.');
        this.creating.set(false);
      },
    });
  }

  goToSession(id: number): void {
    this.router.navigate(['/sessions', id]);
  }

  headingFor(f: FilterMode): string {
    switch (f) {
      case 'Draft':
        return 'Draft Sessions';
      case 'Validated':
        return 'Validated Sessions';
      case 'Archived':
        return 'Archived Sessions';
      default:
        return 'Active Sessions';
    }
  }

  rowIcon(status: SessionStatus): string {
    switch (status) {
      case 'Validated':
        return 'description';
      case 'Archived':
        return 'inventory_2';
      default:
        return 'edit_square';
    }
  }

  rowIconClass(status: SessionStatus): string {
    switch (status) {
      case 'Validated':
        return 'text-primary-container';
      case 'Archived':
        return 'text-on-surface-variant opacity-40';
      default:
        return 'text-on-surface-variant';
    }
  }

  statusBadgeClass(status: SessionStatus): string {
    switch (status) {
      case 'Validated':
        return 'border border-emerald-500/30 text-emerald-400 bg-emerald-500/10';
      case 'Archived':
        return 'border border-dashed border-outline-variant text-on-surface-variant';
      default:
        return 'border border-outline-variant text-on-surface-variant bg-surface-container-highest/20';
    }
  }
}
