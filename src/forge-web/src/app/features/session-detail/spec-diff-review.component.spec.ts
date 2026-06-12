import { ComponentFixture, TestBed } from '@angular/core/testing';
import { SpecDiffReviewComponent } from './spec-diff-review.component';
import { SpecProposalDiff } from '../../core/models/spec-proposal.model';

const BASE_SPEC = `# SPEC — Demo

## Objectif

Initial.

## Règles métier

- **RG1** — première
- **RG2** — deuxième`;

const OPERATIONS_JSON = JSON.stringify({
  operations: [
    { op: 'replace_section', name: 'Objectif', content: 'Nouveau but.' },
    { op: 'delete_item', section: 'Règles métier', id: 'RG2' },
  ],
});

function makeDiff(hashMatches = true): SpecProposalDiff {
  return {
    proposalId: 7,
    baseSpecContent: BASE_SPEC,
    baseSpecHash: 'abc',
    hashMatchesCurrent: hashMatches,
    hunks: [
      {
        opIndex: 0, op: 'replace_section', changeType: 'modify', label: 'Objectif',
        sectionName: 'Objectif', beforeText: 'Initial.', afterText: 'Nouveau but.', editable: true,
      },
      {
        opIndex: 1, op: 'delete_item', changeType: 'delete', label: 'RG2 — Règles métier',
        sectionName: 'Règles métier', beforeText: '- **RG2** — deuxième', afterText: null, editable: false,
      },
    ],
  };
}

function setup(diff: SpecProposalDiff): ComponentFixture<SpecDiffReviewComponent> {
  const fixture = TestBed.createComponent(SpecDiffReviewComponent);
  fixture.componentRef.setInput('diff', diff);
  fixture.componentRef.setInput('operationsJson', OPERATIONS_JSON);
  fixture.detectChanges();
  return fixture;
}

describe('SpecDiffReviewComponent', () => {
  beforeEach(async () => {
    await TestBed.configureTestingModule({ imports: [SpecDiffReviewComponent] }).compileComponents();
  });

  it('renders the spec content and both change hunks with before/after text', () => {
    const fixture = setup(makeDiff());
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('Initial.');           // before (modify) → rouge
    expect(text).toContain('Nouveau but.');        // after (modify) → vert
    expect(text).toContain('- **RG2** — deuxième'); // before (delete) → rouge
    expect(text).toContain('Objectif');
    expect(text).toContain('RG2 — Règles métier');
    expect(text).toContain('2 changements à traiter');
  });

  it('does not render the legacy global apply button nor a yellow "modification" legend', () => {
    const fixture = setup(makeDiff());
    const buttons = Array.from(fixture.nativeElement.querySelectorAll('button')) as HTMLButtonElement[];
    expect(buttons.some((b) => b.textContent?.includes('Appliquer la sélection'))).toBeFalse();
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).not.toContain('modification');
  });

  it('emits accept(null) automatically when every change is kept and nothing edited', () => {
    const fixture = setup(makeDiff());
    let emitted: string | null | undefined = 'unset';
    fixture.componentInstance.accept.subscribe((v) => (emitted = v));

    fixture.componentInstance.keep(0);
    expect(emitted).toBe('unset'); // pas encore tout tranché
    fixture.componentInstance.keep(1);

    expect(emitted).toBeNull();
  });

  it('emits accept with a filtered subset when one change is removed and the rest kept', () => {
    const fixture = setup(makeDiff());
    let emitted: string | null | undefined;
    fixture.componentInstance.accept.subscribe((v) => (emitted = v));

    fixture.componentInstance.keep(0);   // garde le replace_section
    fixture.componentInstance.remove(1); // supprime le delete_item

    expect(emitted).toBeTruthy();
    const parsed = JSON.parse(emitted as string);
    expect(parsed.operations).toHaveSize(1);
    expect(parsed.operations[0].op).toBe('replace_section');
    expect(fixture.componentInstance.keptCount()).toBe(1);
  });

  it('emits reject when all changes are removed', () => {
    const fixture = setup(makeDiff());
    let rejected = false;
    fixture.componentInstance.reject.subscribe(() => (rejected = true));

    fixture.componentInstance.remove(0);
    fixture.componentInstance.remove(1);

    expect(rejected).toBeTrue();
  });

  it('emits accept with overridden content when a kept change is edited', () => {
    const fixture = setup(makeDiff());
    let emitted: string | null | undefined;
    fixture.componentInstance.accept.subscribe((v) => (emitted = v));

    fixture.componentInstance.setEdited(0, 'But édité par moi.');
    fixture.componentInstance.keep(0);
    fixture.componentInstance.keep(1);

    expect(emitted).toBeTruthy();
    const parsed = JSON.parse(emitted as string);
    const replace = parsed.operations.find((o: { op: string }) => o.op === 'replace_section');
    expect(replace.content).toBe('But édité par moi.');
  });

  it('rejectAll emits reject immediately', () => {
    const fixture = setup(makeDiff());
    let rejected = false;
    fixture.componentInstance.reject.subscribe(() => (rejected = true));
    fixture.componentInstance.rejectAll();
    expect(rejected).toBeTrue();
  });

  // --- Spec vide : tout pré-gardé, commit déclenché par « Valider » (pas d'auto-commit) ---

  const EMPTY_OPS_JSON = JSON.stringify({
    operations: [
      { op: 'add_section', name: 'Objectif', content: 'But initial.' },
      { op: 'add_section', name: 'Règles métier', content: '- **RG1** — première' },
    ],
  });

  function makeEmptyDiff(): SpecProposalDiff {
    return {
      proposalId: 8,
      baseSpecContent: '',
      baseSpecHash: 'empty',
      hashMatchesCurrent: true,
      hunks: [
        { opIndex: 0, op: 'add_section', changeType: 'add', label: 'Objectif',
          sectionName: 'Objectif', beforeText: null, afterText: 'But initial.', editable: true },
        { opIndex: 1, op: 'add_section', changeType: 'add', label: 'Règles métier',
          sectionName: 'Règles métier', beforeText: null, afterText: '- **RG1** — première', editable: true },
      ],
    };
  }

  function setupEmpty(): ComponentFixture<SpecDiffReviewComponent> {
    const fixture = TestBed.createComponent(SpecDiffReviewComponent);
    fixture.componentRef.setInput('diff', makeEmptyDiff());
    fixture.componentRef.setInput('operationsJson', EMPTY_OPS_JSON);
    fixture.detectChanges();
    return fixture;
  }

  it('empty spec — pre-keeps all changes and shows a "Valider" button without auto-committing', () => {
    const fixture = setupEmpty();
    let emitted: string | null | undefined = 'unset';
    fixture.componentInstance.accept.subscribe((v) => (emitted = v));

    expect(fixture.componentInstance.isInitialBuild()).toBeTrue();
    // tout pré-gardé → 0 restant, mais aucun accept émis tant que Valider non cliqué
    expect(fixture.componentInstance.remainingCount()).toBe(0);
    expect(emitted).toBe('unset');

    const buttons = Array.from(fixture.nativeElement.querySelectorAll('button')) as HTMLButtonElement[];
    expect(buttons.some((b) => b.textContent?.includes("Valider l'ajout"))).toBeTrue();
  });

  it('empty spec — validate() emits accept(null) when everything pre-kept and unedited', () => {
    const fixture = setupEmpty();
    let emitted: string | null | undefined = 'unset';
    fixture.componentInstance.accept.subscribe((v) => (emitted = v));

    fixture.componentInstance.validate();

    expect(emitted).toBeNull();
  });

  it('empty spec — removing one then validating emits a filtered subset', () => {
    const fixture = setupEmpty();
    let emitted: string | null | undefined;
    fixture.componentInstance.accept.subscribe((v) => (emitted = v));

    fixture.componentInstance.remove(1); // retire la 2e section
    expect(emitted).toBeUndefined();     // toujours pas d'auto-commit en mode initial
    fixture.componentInstance.validate();

    const parsed = JSON.parse(emitted as string);
    expect(parsed.operations).toHaveSize(1);
    expect(parsed.operations[0].name).toBe('Objectif');
  });

  it('disables per-change actions and shows a conflict banner when hash does not match', () => {
    const fixture = setup(makeDiff(false));
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('conflit');

    const buttons = Array.from(fixture.nativeElement.querySelectorAll('button')) as HTMLButtonElement[];
    const keepBtn = buttons.find((b) => b.textContent?.trim() === 'Garder');
    const removeBtn = buttons.find((b) => b.textContent?.trim() === 'Supprimer');
    expect(keepBtn?.disabled).toBeTrue();
    expect(removeBtn?.disabled).toBeTrue();
  });
});
