import { ComponentFixture, TestBed } from '@angular/core/testing';
import { SpecProposalCardComponent } from './spec-proposal-card.component';
import { ProposalEvent } from '../../core/models/spec-proposal.model';

function makeProposal(opsJson?: string): ProposalEvent {
  return {
    proposalId: 42,
    messageId: 100,
    baseSpecHash: 'aaaabbbbccccdddd0000111122223333444455556666777788889999aaaabbbb',
    operationsJson: opsJson ?? JSON.stringify({
      baseSpecHash: 'x',
      operations: [
        { op: 'append_to_section', name: 'Règles métier', content: '- **RG8** — Nouvelle' },
        { op: 'update_item', section: 'Critères d\'acceptation', id: 'CA3', content: '- **CA3** — Modifié' },
      ],
    }),
  };
}

describe('SpecProposalCardComponent', () => {
  let fixture: ComponentFixture<SpecProposalCardComponent>;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [SpecProposalCardComponent],
    }).compileComponents();

    fixture = TestBed.createComponent(SpecProposalCardComponent);
  });

  it('shows the operation count and summary lines', () => {
    fixture.componentRef.setInput('proposal', makeProposal());
    fixture.detectChanges();

    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('2 opérations');
    expect(text).toContain('append_to_section');
    expect(text).toContain('update_item');
    expect(text).toContain('Règles métier');
    expect(text).toContain('CA3');
  });

  it('emits accept with null when Accepter is clicked (no edit)', () => {
    fixture.componentRef.setInput('proposal', makeProposal());
    fixture.detectChanges();

    let emitted: string | null | undefined;
    fixture.componentInstance.accept.subscribe((v) => (emitted = v));

    const buttons = Array.from(fixture.nativeElement.querySelectorAll('button')) as HTMLButtonElement[];
    const acceptBtn = buttons.find((b) => b.textContent?.trim() === 'Accepter');
    expect(acceptBtn).toBeTruthy();
    acceptBtn!.click();

    expect(emitted).toBeNull();
  });

  it('emits reject when Rejeter is clicked', () => {
    fixture.componentRef.setInput('proposal', makeProposal());
    fixture.detectChanges();

    let rejected = false;
    fixture.componentInstance.reject.subscribe(() => (rejected = true));

    const buttons = Array.from(fixture.nativeElement.querySelectorAll('button')) as HTMLButtonElement[];
    const rejectBtn = buttons.find((b) => b.textContent?.trim() === 'Rejeter');
    rejectBtn!.click();

    expect(rejected).toBeTrue();
  });

  it('emits accept with edited JSON when "Accepter (édité)" is clicked after toggling edit', () => {
    fixture.componentRef.setInput('proposal', makeProposal());
    fixture.detectChanges();

    fixture.componentInstance.toggleEdit();
    fixture.detectChanges();

    fixture.componentInstance.editedJson = '{"operations":[{"op":"replace_section","name":"Objectif","content":"Modifié manuellement."}]}';
    let emitted: string | null | undefined;
    fixture.componentInstance.accept.subscribe((v) => (emitted = v));

    const buttons = Array.from(fixture.nativeElement.querySelectorAll('button')) as HTMLButtonElement[];
    const acceptEditedBtn = buttons.find((b) => b.textContent?.trim() === 'Accepter (édité)');
    expect(acceptEditedBtn).toBeTruthy();
    acceptEditedBtn!.click();

    expect(emitted).toContain('Modifié manuellement');
  });
});
