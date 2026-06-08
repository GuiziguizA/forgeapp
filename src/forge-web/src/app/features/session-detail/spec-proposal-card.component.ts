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
    <div style="border: 1px solid #ccc; border-radius: 6px; padding: 0.75rem; background: #f7f9fc; margin: 0.5rem 0;">
      <div style="display: flex; align-items: center; gap: 0.75rem; margin-bottom: 0.5rem;">
        <strong style="color: #0050a0;">→ Proposition de modification</strong>
        <span style="font-size: 0.75rem; color: #666;">
          #{{ proposal().proposalId }} · {{ operationCount() }} opération{{ operationCount() > 1 ? 's' : '' }}
        </span>
      </div>

      @if (!editing()) {
        <ul style="margin: 0.25rem 0 0.5rem 1.25rem; font-size: 0.85rem;">
          @for (op of operationsSummary(); track $index) {
            <li><code>{{ op }}</code></li>
          }
        </ul>

        <details style="font-size: 0.8rem; margin-bottom: 0.5rem;">
          <summary style="cursor: pointer; color: #555;">Voir le JSON brut</summary>
          <pre style="background: #fff; padding: 0.5rem; border: 1px solid #eee; overflow-x: auto; max-height: 200px;">{{ formattedJson() }}</pre>
        </details>
      } @else {
        <textarea
          [(ngModel)]="editedJson"
          rows="10"
          style="width: 100%; font-family: monospace; font-size: 0.8rem; padding: 0.4rem; box-sizing: border-box;"
        ></textarea>
      }

      @if (errorMsg()) {
        <p style="color: #c00; margin: 0.25rem 0; font-size: 0.85rem;">{{ errorMsg() }}</p>
      }

      <div style="display: flex; gap: 0.5rem; align-items: center;">
        @if (!editing()) {
          <button
            type="button"
            (click)="accept.emit(null)"
            [disabled]="processing()"
            style="background: #0070c0; color: white; border: none; padding: 0.4rem 0.8rem; cursor: pointer; border-radius: 3px;"
          >Accepter</button>

          <button
            type="button"
            (click)="reject.emit()"
            [disabled]="processing()"
            style="background: #c0392b; color: white; border: none; padding: 0.4rem 0.8rem; cursor: pointer; border-radius: 3px;"
          >Rejeter</button>

          <button
            type="button"
            (click)="toggleEdit()"
            [disabled]="processing()"
            style="padding: 0.4rem 0.8rem; cursor: pointer; border-radius: 3px;"
          >Éditer</button>
        } @else {
          <button
            type="button"
            (click)="applyEdit()"
            [disabled]="processing()"
            style="background: #0070c0; color: white; border: none; padding: 0.4rem 0.8rem; cursor: pointer; border-radius: 3px;"
          >Accepter (édité)</button>

          <button
            type="button"
            (click)="cancelEdit()"
            [disabled]="processing()"
            style="padding: 0.4rem 0.8rem; cursor: pointer; border-radius: 3px;"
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
