import { ChangeDetectionStrategy, Component, computed, EventEmitter, input, Output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { SpecDiffHunk, SpecProposalDiff } from '../../core/models/spec-proposal.model';
import { MarkdownViewComponent } from '../../shared/markdown-view.component';

interface SectionView {
  name: string | null;
  text: string;
  hunks: SpecDiffHunk[];
}

type Resolution = 'kept' | 'removed';

/**
 * Revue inline par changement, rendue dans le panneau Spécification.
 * Affiche la spec courante par sections ; les changements proposés sont attachés à leur section.
 * Chaque changement se traite individuellement : « Garder » (vert = ajout) ou « Supprimer » (rouge
 * = suppression). Une modification est décomposée en bloc rouge (ancien) + bloc vert (nouveau).
 * Quand TOUS les changements sont tranchés, le commit part automatiquement (accept du sous-ensemble
 * gardé, ou reject si rien n'est gardé) — pas de bouton global. La persistance se fait en une passe
 * côté backend, donc sans risque d'ordre ni conflit de hash.
 */
@Component({
  selector: 'app-spec-diff-review',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, MarkdownViewComponent],
  template: `
    <div class="rounded-lg border border-outline-variant/30 bg-surface-container-lowest overflow-hidden">
      <!-- En-tête -->
      <div class="flex items-center gap-md px-md py-sm border-b border-outline-variant/20 bg-surface-container-low flex-wrap">
        <strong class="text-primary font-body-md text-body-md flex items-center gap-xs">
          <span class="material-symbols-outlined text-[18px]">rate_review</span> Proposition de Claude
        </strong>
        <span class="font-code-md text-code-md text-on-surface-variant">
          @if (remainingCount() > 0) {
            {{ remainingCount() }} changement{{ remainingCount() > 1 ? 's' : '' }} à traiter
          } @else {
            tous les changements traités
          }
        </span>
        <span class="ml-auto flex gap-md text-[11px] text-on-surface-variant">
          <span class="flex items-center gap-xs"><span class="inline-block w-3 h-3 rounded-sm bg-[#86efac]/20 border border-[#86efac]"></span> ajout</span>
          <span class="flex items-center gap-xs"><span class="inline-block w-3 h-3 rounded-sm bg-[#ffb4ab]/20 border border-[#ffb4ab]"></span> suppression</span>
        </span>
      </div>

      @if (!diff().hashMatchesCurrent) {
        <p class="m-0 px-md py-sm bg-error-container/40 text-error font-body-md text-body-md border-b border-outline-variant/20">
          ⚠ La spec a été modifiée depuis cette proposition — application bloquée (conflit). Régénérez une proposition.
        </p>
      }

      <!-- Corps : spec par sections, suggestions inline -->
      <div class="px-md py-sm max-h-[520px] overflow-y-auto custom-scrollbar">
        @for (sec of sections(); track $index) {
          @if (sec.text) {
            <app-markdown-view [content]="sec.text" class="text-on-surface-variant" />
          }
          @for (h of sec.hunks; track h.opIndex) {
            <div
              class="my-sm rounded px-sm py-sm border-l-4 transition-opacity"
              [style.border-left-color]="cardAccent(h)"
              [style.background]="cardBg(h)"
              [style.opacity]="resolution()[h.opIndex] === 'removed' ? '0.45' : '1'"
            >
              <div class="flex items-center gap-sm mb-xs flex-wrap">
                <code class="font-code-md text-code-md text-on-surface">{{ h.label }}</code>
                @if (resolution()[h.opIndex] === 'kept') {
                  <span class="text-[12px] text-emerald-400 flex items-center gap-xs"><span class="material-symbols-outlined text-[14px]">check</span> gardé</span>
                } @else if (resolution()[h.opIndex] === 'removed') {
                  <span class="text-[12px] text-[#ffb4ab] flex items-center gap-xs"><span class="material-symbols-outlined text-[14px]">block</span> supprimé</span>
                }
                <span class="ml-auto flex gap-xs">
                  <button type="button" (click)="keep(h.opIndex)" [disabled]="processing() || !diff().hashMatchesCurrent"
                    class="px-sm py-[2px] rounded text-[12px] border border-emerald-500/50 transition-colors disabled:opacity-40 disabled:cursor-not-allowed"
                    [class]="resolution()[h.opIndex] === 'kept' ? 'text-on-primary bg-emerald-600' : 'text-emerald-400 bg-transparent hover:bg-emerald-600/10'"
                  >Garder</button>
                  <button type="button" (click)="remove(h.opIndex)" [disabled]="processing() || !diff().hashMatchesCurrent"
                    class="px-sm py-[2px] rounded text-[12px] border border-error/50 transition-colors disabled:opacity-40 disabled:cursor-not-allowed"
                    [class]="resolution()[h.opIndex] === 'removed' ? 'text-on-error bg-error' : 'text-error bg-transparent hover:bg-error/10'"
                  >Supprimer</button>
                  @if (h.editable && resolution()[h.opIndex] !== 'removed') {
                    <button type="button" (click)="toggleEdit(h.opIndex)" [disabled]="processing() || !diff().hashMatchesCurrent"
                      class="px-sm py-[2px] rounded text-[12px] border border-outline-variant/50 text-on-surface-variant hover:bg-surface-container-high transition-colors disabled:opacity-40 disabled:cursor-not-allowed"
                    >{{ editing()[h.opIndex] ? 'Fermer' : 'Éditer' }}</button>
                  }
                </span>
              </div>

              <!-- Ancien texte (suppression / partie supprimée d'une modification) -->
              @if (h.beforeText !== null) {
                <pre class="m-0 mb-xs whitespace-pre-wrap font-code-md text-code-md line-through px-sm py-xs rounded text-[#ffb4ab] bg-[#ffb4ab]/10">{{ h.beforeText }}</pre>
              }

              <!-- Nouveau texte (ajout / partie ajoutée d'une modification) -->
              @if (h.afterText !== null) {
                @if (editing()[h.opIndex]) {
                  <textarea [ngModel]="editedContent()[h.opIndex]" (ngModelChange)="setEdited(h.opIndex, $event)"
                    rows="4" class="w-full box-border font-code-md text-code-md p-sm rounded bg-surface-container-lowest border border-outline-variant/30 text-on-surface focus:outline-none focus:border-primary/40"></textarea>
                } @else {
                  <pre class="m-0 whitespace-pre-wrap font-code-md text-code-md px-sm py-xs rounded text-[#86efac] bg-[#86efac]/10">{{ editedContent()[h.opIndex] }}</pre>
                }
              }
            </div>
          }
        }
      </div>

      @if (errorMsg()) {
        <p class="m-0 px-md py-sm text-error font-body-md text-body-md">{{ errorMsg() }}</p>
      }

      <!-- Pied : progression + rejet global (raccourci) -->
      <div class="flex gap-sm items-center px-md py-sm border-t border-outline-variant/20">
        @if (processing()) {
          <span class="text-on-surface-variant font-body-md text-body-md">Application…</span>
        } @else if (isInitialBuild()) {
          <span class="text-on-surface-variant/70 font-body-md text-body-md">
            Spec vide — tout est pré-gardé. Éditez si besoin, puis validez l'ajout.
          </span>
        } @else {
          <span class="text-on-surface-variant/70 font-body-md text-body-md">
            Gardez ou supprimez chaque changement — la spec se met à jour automatiquement une fois tout traité.
          </span>
        }
        <span class="ml-auto flex gap-sm">
          @if (isInitialBuild()) {
            <button type="button" (click)="validate()" [disabled]="processing() || !diff().hashMatchesCurrent"
              class="border border-emerald-500/50 text-on-primary bg-emerald-600 font-body-md text-body-md px-md h-9 rounded-lg hover:opacity-90 transition-opacity disabled:opacity-40 disabled:cursor-not-allowed flex items-center gap-xs"
            ><span class="material-symbols-outlined text-[18px]">check</span> Valider l'ajout</button>
          }
          <button type="button" (click)="rejectAll()" [disabled]="processing()"
            class="border border-error/50 text-error font-body-md text-body-md px-md h-9 rounded-lg hover:bg-error-container/20 transition-colors disabled:opacity-40 disabled:cursor-not-allowed"
          >Tout rejeter</button>
        </span>
      </div>
    </div>
  `,
})
export class SpecDiffReviewComponent {
  readonly diff = input.required<SpecProposalDiff>();
  /** JSON-ops d'origine (depuis ProposalEvent) — source pour reconstruire la sélection. */
  readonly operationsJson = input.required<string>();
  readonly processing = input<boolean>(false);
  readonly errorMsg = input<string | null>(null);

  /** editedOperationsJson | null (null = accepter la proposition d'origine telle quelle) */
  @Output() accept = new EventEmitter<string | null>();
  @Output() reject = new EventEmitter<void>();

  private readonly resolutionState = signal<Record<number, Resolution>>({});
  private readonly editState = signal<Record<number, boolean>>({});
  private readonly editedState = signal<Record<number, string>>({});

  /** Spec vide à l'origine : tout est pré-gardé, commit déclenché par le bouton « Valider » (pas d'auto-commit). */
  readonly isInitialBuild = computed(() => this.diff().baseSpecContent.trim() === '');

  /** Résolution effective : en mode initial build, défaut « kept » pour les hunks non tranchés. */
  readonly resolution = computed<Record<number, Resolution>>(() => {
    const explicit = this.resolutionState();
    if (!this.isInitialBuild()) return explicit;
    const base: Record<number, Resolution> = {};
    for (const h of this.diff().hunks) base[h.opIndex] = 'kept';
    return { ...base, ...explicit };
  });
  readonly editing = this.editState.asReadonly();
  readonly editedContent = computed(() => {
    // Valeurs par défaut = afterText de chaque hunk, surchargées par les éditions utilisateur.
    const base: Record<number, string> = {};
    for (const h of this.diff().hunks) {
      if (h.afterText !== null) base[h.opIndex] = h.afterText;
    }
    return { ...base, ...this.editedState() };
  });

  readonly totalCount = computed(() => this.diff().hunks.length);
  readonly remainingCount = computed(() => {
    const r = this.resolution();
    return this.diff().hunks.filter((h) => r[h.opIndex] === undefined).length;
  });
  readonly keptCount = computed(() => {
    const r = this.resolution();
    return this.diff().hunks.filter((h) => r[h.opIndex] === 'kept').length;
  });

  /** Opérations d'origine parsées (tableau aligné sur opIndex). */
  private readonly originalOps = computed<Record<string, unknown>[]>(() => {
    try {
      const parsed = JSON.parse(this.operationsJson());
      const ops = Array.isArray(parsed) ? parsed : parsed?.operations;
      return Array.isArray(ops) ? ops : [];
    } catch {
      return [];
    }
  });

  /** Spec découpée par sections, hunks attachés à leur section (ou en fin si section absente). */
  readonly sections = computed<SectionView[]>(() => {
    const content = this.diff().baseSpecContent.replace(/\r\n/g, '\n');
    const hunks = this.diff().hunks;
    const views: SectionView[] = [];
    const byName = new Map<string, SectionView>();

    const lines = content.split('\n');
    let current: SectionView | null = null;
    let buffer: string[] = [];
    const flush = () => {
      if (current) {
        current.text = buffer.join('\n').replace(/\n+$/, '');
        views.push(current);
        if (current.name) byName.set(current.name, current);
      }
      buffer = [];
    };
    for (const line of lines) {
      if (line.startsWith('## ')) {
        flush();
        current = { name: line.slice(3).trim(), text: '', hunks: [] };
        buffer.push(line);
      } else if (current) {
        buffer.push(line);
      } else {
        if (!current && views.length === 0 && buffer.length === 0) {
          current = { name: null, text: '', hunks: [] };
        }
        buffer.push(line);
      }
    }
    flush();

    const trailing: SpecDiffHunk[] = [];
    for (const h of hunks) {
      const target = h.sectionName ? byName.get(h.sectionName) : undefined;
      if (target) target.hunks.push(h);
      else trailing.push(h);
    }
    if (trailing.length > 0) {
      views.push({ name: null, text: '', hunks: trailing });
    }
    return views;
  });

  /** Garde ce changement ; déclenche le commit si tout est tranché. */
  keep(opIndex: number): void {
    this.resolutionState.update((s) => ({ ...s, [opIndex]: 'kept' }));
    this.finalizeIfComplete();
  }

  /** Supprime ce changement ; déclenche le commit si tout est tranché. */
  remove(opIndex: number): void {
    this.editState.update((s) => ({ ...s, [opIndex]: false }));
    this.resolutionState.update((s) => ({ ...s, [opIndex]: 'removed' }));
    this.finalizeIfComplete();
  }

  toggleEdit(opIndex: number): void {
    this.editState.update((s) => ({ ...s, [opIndex]: !s[opIndex] }));
  }

  setEdited(opIndex: number, value: string): void {
    this.editedState.update((s) => ({ ...s, [opIndex]: value }));
  }

  /** Rejet immédiat de toute la proposition (raccourci). */
  rejectAll(): void {
    this.reject.emit();
  }

  /** Validation explicite (mode spec vide) : commit du sous-ensemble gardé. */
  validate(): void {
    this.commitSelection();
  }

  /**
   * Auto-commit quand tous les changements sont tranchés.
   * Suspendu en mode initial build : le commit attend le bouton « Valider ».
   */
  private finalizeIfComplete(): void {
    if (this.isInitialBuild()) return;
    if (this.remainingCount() > 0) return;
    this.commitSelection();
  }

  /** Émet accept(sous-ensemble gardé) / accept(null) / reject selon la résolution effective. */
  private commitSelection(): void {
    const resolution = this.resolution();
    const edited = this.editedState();
    const ops = this.originalOps();
    const hunks = this.diff().hunks;

    const keptHunks = hunks.filter((h) => resolution[h.opIndex] === 'kept');
    if (keptHunks.length === 0) {
      this.reject.emit();
      return;
    }

    const anyEdited = keptHunks.some((h) => edited[h.opIndex] !== undefined && edited[h.opIndex] !== h.afterText);

    if (keptHunks.length === hunks.length && !anyEdited) {
      // Tout gardé, rien édité → accepter la proposition d'origine telle quelle.
      this.accept.emit(null);
      return;
    }

    const keptOps = keptHunks.map((h) => {
      const original = { ...(ops[h.opIndex] ?? {}) };
      const override = edited[h.opIndex];
      if (override !== undefined && override !== h.afterText) {
        original['content'] = override;
      }
      return original;
    });

    this.accept.emit(JSON.stringify({ operations: keptOps }));
  }

  /** Couleur d'accent de la carte : vert (ajout), rouge (suppression), neutre (modification = rouge+vert interne). */
  cardAccent(h: SpecDiffHunk): string {
    if (h.changeType === 'add') return '#86efac';
    if (h.changeType === 'delete') return '#ffb4ab';
    return 'rgba(148,163,184,0.5)';
  }
  cardBg(h: SpecDiffHunk): string {
    if (h.changeType === 'add') return 'rgba(34,197,94,0.06)';
    if (h.changeType === 'delete') return 'rgba(255,180,171,0.06)';
    return 'transparent';
  }
}
