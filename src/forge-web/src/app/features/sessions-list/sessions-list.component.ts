import {
  ChangeDetectionStrategy,
  Component,
  inject,
  OnInit,
  signal,
  computed,
} from '@angular/core';
import { DatePipe } from '@angular/common';
import { Router } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { SessionsApiService } from '../../core/services/sessions-api.service';
import { Session, SessionStatus } from '../../core/models/session.model';
import { PagedResult } from '../../core/models/paged-result.model';

type FilterMode = 'all' | 'Draft' | 'Validated';

@Component({
  selector: 'app-sessions-list',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, DatePipe],
  template: `
    <div style="padding: 1rem; font-family: sans-serif;">
      <h1>Sessions</h1>

      <!-- Créer une nouvelle session -->
      <div style="margin-bottom: 1rem; display: flex; gap: 0.5rem; align-items: center;">
        <input
          type="text"
          placeholder="Titre de la session"
          [(ngModel)]="newTitle"
          style="padding: 0.4rem 0.6rem; min-width: 250px;"
        />
        <button (click)="createSession()" [disabled]="!newTitle.trim() || creating()">
          {{ creating() ? 'Création…' : 'Nouvelle session' }}
        </button>
        @if (createError()) {
          <span style="color: red;">{{ createError() }}</span>
        }
      </div>

      <!-- Filtres -->
      <div style="margin-bottom: 0.75rem; display: flex; gap: 0.5rem;">
        <button (click)="filter.set('all')" [style.fontWeight]="filter() === 'all' ? 'bold' : 'normal'">Toutes</button>
        <button (click)="filter.set('Draft')" [style.fontWeight]="filter() === 'Draft' ? 'bold' : 'normal'">Draft</button>
        <button (click)="filter.set('Validated')" [style.fontWeight]="filter() === 'Validated' ? 'bold' : 'normal'">Validées</button>
      </div>

      <!-- Liste -->
      @if (loading()) {
        <p>Chargement…</p>
      } @else if (loadError()) {
        <p style="color: red;">{{ loadError() }}</p>
      } @else {
        <table style="width: 100%; border-collapse: collapse;">
          <thead>
            <tr style="background: #f0f0f0;">
              <th style="text-align: left; padding: 0.4rem 0.6rem;">Titre</th>
              <th style="text-align: left; padding: 0.4rem 0.6rem;">Statut</th>
              <th style="text-align: left; padding: 0.4rem 0.6rem;">Mis à jour</th>
            </tr>
          </thead>
          <tbody>
            @for (session of filteredSessions(); track session.id) {
              <tr
                (click)="goToSession(session.id)"
                style="cursor: pointer; border-top: 1px solid #e0e0e0;"
                onmouseenter="this.style.background='#f9f9f9'"
                onmouseleave="this.style.background=''"
              >
                <td style="padding: 0.4rem 0.6rem;">{{ session.title }}</td>
                <td style="padding: 0.4rem 0.6rem;">{{ session.status }}</td>
                <td style="padding: 0.4rem 0.6rem;">{{ session.updatedAt | date: 'dd/MM/yyyy HH:mm' }}</td>
              </tr>
            } @empty {
              <tr><td colspan="3" style="padding: 0.6rem; color: #666;">Aucune session.</td></tr>
            }
          </tbody>
        </table>

        <!-- Pagination -->
        <div style="margin-top: 0.75rem; display: flex; gap: 0.5rem; align-items: center;">
          <button (click)="prevPage()" [disabled]="currentPage() <= 1">Préc.</button>
          <span>Page {{ currentPage() }} / {{ totalPages() }}</span>
          <button (click)="nextPage()" [disabled]="currentPage() >= totalPages()">Suiv.</button>
        </div>
      }
    </div>
  `,
})
export class SessionsListComponent implements OnInit {
  private readonly sessionsApi = inject(SessionsApiService);
  private readonly router = inject(Router);

  readonly sessions = signal<Session[]>([]);
  readonly currentPage = signal(1);
  readonly totalPages = signal(1);
  readonly loading = signal(false);
  readonly loadError = signal<string | null>(null);
  readonly filter = signal<FilterMode>('all');

  readonly creating = signal(false);
  readonly createError = signal<string | null>(null);
  newTitle = '';

  // Filtre côté client sur la page chargée.
  // NOTE: le backend supporte includeArchived mais pas de filtre par status spécifique.
  // Les sessions archivées sont exclues par défaut (includeArchived=false).
  readonly filteredSessions = computed(() => {
    const f = this.filter();
    const list = this.sessions();
    if (f === 'all') return list;
    return list.filter((s) => s.status === f);
  });

  ngOnInit(): void {
    this.loadPage(1);
  }

  loadPage(page: number): void {
    this.loading.set(true);
    this.loadError.set(null);
    this.sessionsApi.list(page, 10, false).subscribe({
      next: (result: PagedResult<Session>) => {
        this.sessions.set(result.items);
        this.currentPage.set(result.page);
        this.totalPages.set(result.totalPages);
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
}
