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
import { SpecVersion } from '../../core/models/spec-version.model';

@Component({
  selector: 'app-spec-versions',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe],
  template: `
    <div style="padding: 1rem; font-family: sans-serif; max-width: 900px;">
      <a (click)="router.navigate(['/sessions', sessionId])" style="cursor:pointer; color:#0070c0;">
        ← Retour à la session
      </a>
      <h1>Versions de la spécification</h1>

      @if (loading()) {
        <p>Chargement…</p>
      } @else if (loadError()) {
        <p style="color:red;">{{ loadError() }}</p>
      } @else {
        <div style="display: flex; gap: 1rem;">
          <!-- Liste versions -->
          <div style="min-width: 200px; border-right: 1px solid #ddd; padding-right: 1rem;">
            @for (v of versions(); track v.id) {
              <div
                (click)="selectedVersion.set(v)"
                style="padding: 0.4rem 0.6rem; cursor: pointer; border-radius: 4px; margin-bottom: 0.25rem;"
                [style.background]="selectedVersion()?.id === v.id ? '#e8f0fe' : 'transparent'"
              >
                <div style="font-weight: bold;">v{{ v.versionNumber }}</div>
                <div style="font-size: 0.8rem; color: #666;">{{ v.createdAt | date: 'dd/MM/yyyy HH:mm' }}</div>
              </div>
            } @empty {
              <p style="color: #aaa;">Aucune version.</p>
            }
          </div>

          <!-- Contenu version sélectionnée -->
          <div style="flex: 1;">
            @if (selectedVersion()) {
              <h3>Version {{ selectedVersion()!.versionNumber }}</h3>
              <textarea
                [value]="selectedVersion()!.content"
                readonly
                rows="20"
                style="width: 100%; font-family: monospace; font-size: 0.9rem; resize: vertical; padding: 0.4rem;"
              ></textarea>
            } @else {
              <p style="color: #aaa;">Sélectionnez une version à gauche.</p>
            }
          </div>
        </div>
      }
    </div>
  `,
})
export class SpecVersionsComponent implements OnInit {
  readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly specVersionsApi = inject(SpecVersionsApiService);

  sessionId = 0;

  readonly versions = signal<SpecVersion[]>([]);
  readonly selectedVersion = signal<SpecVersion | null>(null);
  readonly loading = signal(true);
  readonly loadError = signal<string | null>(null);

  ngOnInit(): void {
    const idStr = this.route.snapshot.paramMap.get('id');
    this.sessionId = idStr ? parseInt(idStr, 10) : 0;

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
}
