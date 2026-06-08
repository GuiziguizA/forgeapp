import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router } from '@angular/router';
import { of } from 'rxjs';

import { SessionDetailComponent } from './session-detail.component';
import { SessionsApiService } from '../../core/services/sessions-api.service';
import { MessagesApiService } from '../../core/services/messages-api.service';
import { SpecVersionsApiService } from '../../core/services/spec-versions-api.service';
import { ExportApiService } from '../../core/services/export-api.service';
import { API_BASE_URL } from '../../core/tokens';
import { Session } from '../../core/models/session.model';

function makeSession(overrides: Partial<Session> = {}): Session {
  return {
    id: 1,
    title: 'Test',
    status: 'Draft',
    jiraProjectKey: null,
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

  function setup(sessionStatus: Session['status']): void {
    sessionsApi.get.and.returnValue(of(makeSession({ id: 1, status: sessionStatus })));
    messagesApi.list.and.returnValue(of([]));
    specVersionsApi.list.and.returnValue(of([]));

    fixture.detectChanges(); // déclenche ngOnInit → loadAll()
  }

  beforeEach(async () => {
    sessionsApi = jasmine.createSpyObj('SessionsApiService', [
      'get', 'list', 'create', 'validate', 'archive',
    ]);
    messagesApi = jasmine.createSpyObj('MessagesApiService', ['send', 'list', 'streamSse']);
    specVersionsApi = jasmine.createSpyObj('SpecVersionsApiService', ['list', 'save']);
    exportApi = jasmine.createSpyObj('ExportApiService', ['exportToJira']);

    await TestBed.configureTestingModule({
      imports: [SessionDetailComponent],
      providers: [
        { provide: SessionsApiService, useValue: sessionsApi },
        { provide: MessagesApiService, useValue: messagesApi },
        { provide: SpecVersionsApiService, useValue: specVersionsApi },
        { provide: ExportApiService, useValue: exportApi },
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

  // copyToSpec — remplace le contenu courant de la textarea par le message Assistant
  it('copyToSpec replace — overwrites specContent with the message content', () => {
    setup('Draft');
    component.specContent = 'ancien contenu';

    component.copyToSpec('# SPEC nouvelle', 'replace');

    expect(component.specContent).toBe('# SPEC nouvelle');
  });

  // copyToSpec — append concatène avec saut de ligne quand specContent n'est pas vide
  it('copyToSpec append — concatenates with newline when specContent is not empty', () => {
    setup('Draft');
    component.specContent = 'partie 1';

    component.copyToSpec('partie 2', 'append');

    expect(component.specContent).toBe('partie 1\n\npartie 2');
  });

  // copyToSpec append — quand specContent est vide, équivalent à replace (pas de \n\n leading)
  it('copyToSpec append on empty spec — just sets the content', () => {
    setup('Draft');
    component.specContent = '';

    component.copyToSpec('contenu initial', 'append');

    expect(component.specContent).toBe('contenu initial');
  });
});
