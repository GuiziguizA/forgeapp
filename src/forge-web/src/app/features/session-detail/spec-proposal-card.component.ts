import { ChangeDetectionStrategy, Component, computed, EventEmitter, input, Output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ProposalEvent } from '../../core/models/spec-proposal.model';

/**
 * Carte inline affichant une proposition JSON-ops produite par Claude (ADR-014).
 * 3 actions : Accepter / Rejeter / Éditer (avant accept).
 */
@Component({
  selector: 'app-spec-proposal-card',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule],
  template: `
    <div class="rounded-lg border border-outline-variant/30 bg-surface-container-lowest p-md my-sm">
      <div class="flex items-center gap-md mb-sm flex-wrap">
        <strong class="text-primary font-body-md text-body-md flex items-center gap-xs">
          <span class="material-symbols-outlined text-[18px]">rate_review</span> Proposition de modification
        </strong>
        <span class="font-code-md text-code-md text-on-surface-variant">
          #{{ proposal().proposalId }} · {{ operationCount() }} opération{{ operationCount() > 1 ? 's' : '' }}
        </span>
      </div>

      @if (!editing()) {
        <ul class="my-xs ml-lg list-disc space-y-xs font-body-md text-body-md text-on-surface">
          @for (op of operationsSummary(); track $index) {
            <li><code class="font-code-md text-code-md">{{ op }}</code></li>
          }
        </ul>

        <details class="mb-sm font-body-md text-body-md text-on-surface-variant">
          <summary class="cursor-pointer hover:text-on-surface transition-colors">Voir le JSON brut</summary>
          <pre class="mt-xs bg-surface-container-low border border-outline-variant/20 rounded p-sm overflow-x-auto max-h-[200px] font-code-md text-code-md text-on-surface custom-scrollbar">{{ formattedJson() }}</pre>
        </details>
      } @else {
        <textarea
          [(ngModel)]="editedJson"
          rows="10"
          class="w-full box-border bg-surface-container-low border border-outline-variant/30 rounded p-sm font-code-md text-code-md text-on-surface focus:outline-none focus:border-primary/40 custom-scrollbar"
        ></textarea>
      }

      @if (errorMsg()) {
        <p class="text-error font-body-md text-body-md my-xs">{{ errorMsg() }}</p>
      }

      <div class="flex gap-sm items-center mt-sm flex-wrap">
        @if (!editing()) {
          <button
            type="button"
            (click)="accept.emit(null)"
            [disabled]="processing()"
            class="bg-primary text-on-primary-fixed font-body-md text-body-md font-bold px-md h-9 rounded-lg hover:opacity-90 transition-opacity disabled:opacity-40 disabled:cursor-not-allowed"
          >Accepter</button>

          <button
            type="button"
            (click)="reject.emit()"
            [disabled]="processing()"
            class="border border-error/50 text-error font-body-md text-body-md px-md h-9 rounded-lg hover:bg-error-container/20 transition-colors disabled:opacity-40 disabled:cursor-not-allowed"
          >Rejeter</button>

          <button
            type="button"
            (click)="toggleEdit()"
            [disabled]="processing()"
            class="border border-outline-variant/50 text-on-surface font-body-md text-body-md px-md h-9 rounded-lg hover:bg-surface-container-high transition-colors disabled:opacity-40 disabled:cursor-not-allowed"
          >Éditer</button>
        } @else {
          <button
            type="button"
            (click)="applyEdit()"
            [disabled]="processing()"
            class="bg-primary text-on-primary-fixed font-body-md text-body-md font-bold px-md h-9 rounded-lg hover:opacity-90 transition-opacity disabled:opacity-40 disabled:cursor-not-allowed"
          >Accepter (édité)</button>

          <button
            type="button"
            (click)="cancelEdit()"
            [disabled]="processing()"
            class="border border-outline-variant/50 text-on-surface font-body-md text-body-md px-md h-9 rounded-lg hover:bg-surface-container-high transition-colors disabled:opacity-40 disabled:cursor-not-allowed"
          >Annuler l'édition</button>
        }
      </div>
    </div>
  `,
})
export class SpecProposalCardComponent {
  readonly proposal = input.required<ProposalEvent>();
  readonly processing = input<boolean>(false);
  readonly errorMsg = input<string | null>(null);

  @Output() accept = new EventEmitter<string | null>();
  @Output() reject = new EventEmitter<void>();

  readonly editing = signal(false);
  editedJson = '';

  readonly parsedOps = computed(() => {
    try {
      const parsed = JSON.parse(this.proposal().operationsJson);
      return Array.isArray(parsed?.operations) ? parsed.operations : [];
    } catch {
      return [];
    }
  });

  readonly operationCount = computed(() => this.parsedOps().length);

  readonly operationsSummary = computed(() =>
    this.parsedOps().map((op: { op: string; name?: string; section?: string; id?: string }) => {
      const target = op.id ? `${op.section}::${op.id}` : (op.name ?? '?');
      return `${op.op} → ${target}`;
    }),
  );

  readonly formattedJson = computed(() => {
    try {
      return JSON.stringify(JSON.parse(this.proposal().operationsJson), null, 2);
    } catch {
      return this.proposal().operationsJson;
    }
  });

  toggleEdit(): void {
    this.editedJson = this.formattedJson();
    this.editing.set(true);
  }

  cancelEdit(): void {
    this.editing.set(false);
  }

  applyEdit(): void {
    this.accept.emit(this.editedJson);
  }
}
