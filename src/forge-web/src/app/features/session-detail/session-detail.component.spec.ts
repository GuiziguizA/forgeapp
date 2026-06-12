import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router } from '@angular/router';
import { of } from 'rxjs';

import { SessionDetailComponent } from './session-detail.component';
import { SessionsApiService } from '../../core/services/sessions-api.service';
import { MessagesApiService } from '../../core/services/messages-api.service';
import { SpecVersionsApiService } from '../../core/services/spec-versions-api.service';
import { ExportApiService } from '../../core/services/export-api.service';
import { SpecProposalsApiService } from '../../core/services/spec-proposals-api.service';
import { API_BASE_URL } from '../../core/tokens';
import { Session } from '../../core/models/session.model';

function makeSession(overrides: Partial<Session> = {}): Session {
  return {
    id: 1,
    title: 'Test',
    status: 'Draft',
    jiraProjectKey: null,
    currentSpecContent: null,
    createdAt: '2026-01-01T00:00:00Z',
    updatedAt: '2026-01-01T00:00:00Z',
    ...overrides,
  };
}

describe('SessionDetailComponent', () => {
  let component: SessionDetailComponent;
  let fixture: ComponentFixture<SessionDetailComponent>;
  let sessionsApi: jasmine.SpyObj<SessionsApiService>;
  let messagesApi: jasmine.SpyObj<MessagesApiService>;
  let specVersionsApi: jasmine.SpyObj<SpecVersionsApiService>;
  let exportApi: jasmine.SpyObj<ExportApiService>;
  let proposalsApi: jasmine.SpyObj<SpecProposalsApiService>;

  function setup(sessionStatus: Session['status']): void {
    sessionsApi.get.and.returnValue(of(makeSession({ id: 1, status: sessionStatus })));
    messagesApi.list.and.returnValue(of([]));
    specVersionsApi.list.and.returnValue(of([]));

    fixture.detectChanges(); // déclenche ngOnInit → loadAll()
  }

  beforeEach(async () => {
    sessionsApi = jasmine.createSpyObj('SessionsApiService', [
      'get', 'list', 'create', 'validate', 'archive', 'revertToDraft',
    ]);
    messagesApi = jasmine.createSpyObj('MessagesApiService', ['send', 'list', 'streamSse']);
    specVersionsApi = jasmine.createSpyObj('SpecVersionsApiService', ['list', 'save']);
    exportApi = jasmine.createSpyObj('ExportApiService', ['exportToJira']);
    proposalsApi = jasmine.createSpyObj('SpecProposalsApiService', ['list', 'accept', 'reject', 'diff']);

    await TestBed.configureTestingModule({
      imports: [SessionDetailComponent],
      providers: [
        { provide: SessionsApiService, useValue: sessionsApi },
        { provide: MessagesApiService, useValue: messagesApi },
        { provide: SpecVersionsApiService, useValue: specVersionsApi },
        { provide: ExportApiService, useValue: exportApi },
        { provide: SpecProposalsApiService, useValue: proposalsApi },
        { provide: Router, useValue: jasmine.createSpyObj('Router', ['navigate']) },
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { paramMap: { get: () => '1' } } },
        },
        { provide: API_BASE_URL, useValue: 'http://localhost' },
      ],
    }).compileComponents();

    fixture = TestBed.createComponent(SessionDetailComponent);
    component = fixture.componentInstance;
    // Ne pas appeler detectChanges ici : chaque test contrôle l'état du stub avant
  });

  // CA6 — le bouton "Envoyer" est disabled quand le statut est Validated
  it('CA6 — disables send button when session status is Validated', () => {
    setup('Validated');

    const sendBtn = fixture.nativeElement.querySelector(
      'button[disabled]'
    ) as HTMLButtonElement | null;

    // Le bouton Envoyer est disabled via [disabled]="... || session()!.status !== 'Draft' || ..."
    // Cherchons-le par son texte (le libellé est 'Envoyer' ou 'Envoi…')
    const buttons: HTMLButtonElement[] = Array.from(
      fixture.nativeElement.querySelectorAll('button')
    );
    const sendButton = buttons.find(
      (b) => b.textContent?.trim() === 'Envoyer' || b.textContent?.trim() === 'Envoi…'
    );

    expect(sendButton).toBeTruthy();
    expect(sendButton!.disabled).toBeTrue();
  });

  // CA14 — le bouton "Exporter vers Jira" est absent du DOM quand le statut est Draft
  it('CA14 — export Jira button is absent from DOM when session status is Draft', () => {
    setup('Draft');

    const buttons: HTMLButtonElement[] = Array.from(
      fixture.nativeElement.querySelectorAll('button')
    );
    const exportButton = buttons.find(
      (b) =>
        b.textContent?.trim().includes('Exporter vers Jira') ||
        b.textContent?.trim().includes('Export…')
    );

    // Le bouton export est dans un @if (session()!.status === 'Validated') → absent en Draft
    expect(exportButton).toBeUndefined();
  });

  // Le contenu courant (Session.CurrentSpecContent) alimente le panneau, pas une version périmée.
  it('sources specContent from session.currentSpecContent', () => {
    sessionsApi.get.and.returnValue(
      of(makeSession({ id: 1, status: 'Draft', currentSpecContent: '# Spec courante' }))
    );
    messagesApi.list.and.returnValue(of([]));
    specVersionsApi.list.and.returnValue(of([
      { id: 1, sessionId: 1, versionNumber: 1, content: '# Version périmée', createdAt: '2026-01-01T00:00:00Z' } as never,
    ]));

    fixture.detectChanges();

    expect(component.specContent).toBe('# Spec courante');
  });

  // Repli sur la dernière version sauvegardée si aucun contenu courant.
  it('falls back to latest saved version when currentSpecContent is null', () => {
    sessionsApi.get.and.returnValue(of(makeSession({ id: 1, status: 'Draft', currentSpecContent: null })));
    messagesApi.list.and.returnValue(of([]));
    specVersionsApi.list.and.returnValue(of([
      { id: 1, sessionId: 1, versionNumber: 1, content: '# Version 1', createdAt: '2026-01-01T00:00:00Z' } as never,
    ]));

    fixture.detectChanges();

    expect(component.specContent).toBe('# Version 1');
  });

  // Plus de boutons « → Spec (remplacer/ajouter) » : copie manuelle retirée.
  it('does not render manual "→ Spec" copy buttons on assistant messages', () => {
    sessionsApi.get.and.returnValue(of(makeSession({ id: 1, status: 'Draft' })));
    messagesApi.list.and.returnValue(of([
      { id: 1, sessionId: 1, role: 'Assistant', content: 'réponse', createdAt: '2026-01-01T00:00:00Z' } as never,
    ]));
    specVersionsApi.list.and.returnValue(of([]));

    fixture.detectChanges();

    const buttons: HTMLButtonElement[] = Array.from(fixture.nativeElement.querySelectorAll('button'));
    const copyButtons = buttons.filter((b) => b.textContent?.includes('→ Spec'));
    expect(copyButtons.length).toBe(0);
  });

  // Dévalider : bouton présent quand Validated, appelle l'API et repasse en Draft.
  it('shows a "Dévalider" button when Validated and reverts to Draft on click', () => {
    setup('Validated');

    const buttons: HTMLButtonElement[] = Array.from(fixture.nativeElement.querySelectorAll('button'));
    const revertBtn = buttons.find((b) => b.textContent?.includes('Dévalider'));
    expect(revertBtn).toBeTruthy();

    sessionsApi.revertToDraft.and.returnValue(of(makeSession({ id: 1, status: 'Draft' })));
    component.revertToDraft();

    expect(sessionsApi.revertToDraft).toHaveBeenCalledWith(1);
    expect(component.session()!.status).toBe('Draft');
  });

  // En Draft, pas de bouton Dévalider.
  it('does not show "Dévalider" when Draft', () => {
    setup('Draft');
    const buttons: HTMLButtonElement[] = Array.from(fixture.nativeElement.querySelectorAll('button'));
    expect(buttons.some((b) => b.textContent?.includes('Dévalider'))).toBeFalse();
  });

  // Affiche la version de travail (ex. après chargement d'une V1 plus ancienne que la V2 courante).
  it('labels the working version when current content matches an older saved version', () => {
    sessionsApi.get.and.returnValue(
      of(makeSession({ id: 1, status: 'Draft', currentSpecContent: '# V1' }))
    );
    messagesApi.list.and.returnValue(of([]));
    specVersionsApi.list.and.returnValue(of([
      { id: 1, sessionId: 1, versionNumber: 1, content: '# V1', createdAt: '2026-01-01T00:00:00Z' } as never,
      { id: 2, sessionId: 1, versionNumber: 2, content: '# V2', createdAt: '2026-01-02T00:00:00Z' } as never,
    ]));

    fixture.detectChanges();

    expect(component.workingVersionLabel()).toBe('v1');
    expect(component.workingOnSavedVersion()).toBeTrue();
  });

  // Contenu édité ne correspondant à aucune version → « modifié ».
  it('labels working version as "modifié" when content matches no saved version', () => {
    sessionsApi.get.and.returnValue(
      of(makeSession({ id: 1, status: 'Draft', currentSpecContent: '# V1' }))
    );
    messagesApi.list.and.returnValue(of([]));
    specVersionsApi.list.and.returnValue(of([
      { id: 1, sessionId: 1, versionNumber: 1, content: '# V1', createdAt: '2026-01-01T00:00:00Z' } as never,
    ]));
    fixture.detectChanges();

    component.specContent = '# V1 édité';

    expect(component.workingVersionLabel()).toBe('modifié');
    expect(component.workingOnSavedVersion()).toBeFalse();
  });

  // Toggle Aperçu / Éditer : aperçu par défaut (rendu Markdown), édition sur demande.
  it('defaults to preview mode and toggles to edit mode', () => {
    setup('Draft');

    expect(component.specEditing()).toBeFalse();

    component.specEditing.set(true);
    fixture.detectChanges();

    const textarea = fixture.nativeElement.querySelector('textarea[placeholder^="Contenu de la spéc"]');
    expect(textarea).toBeTruthy();
  });
});
