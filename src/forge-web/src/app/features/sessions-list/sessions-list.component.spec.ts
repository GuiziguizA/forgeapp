import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, Router } from '@angular/router';
import { of } from 'rxjs';

import { SessionsListComponent } from './sessions-list.component';
import { SessionsApiService } from '../../core/services/sessions-api.service';
import { Session } from '../../core/models/session.model';
import { PagedResult } from '../../core/models/paged-result.model';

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

function makePagedResult(items: Session[]): PagedResult<Session> {
  return { items, totalCount: items.length, page: 1, pageSize: 10, totalPages: 1 };
}

describe('SessionsListComponent', () => {
  let component: SessionsListComponent;
  let fixture: ComponentFixture<SessionsListComponent>;
  let sessionsApi: jasmine.SpyObj<SessionsApiService>;
  let router: jasmine.SpyObj<Router>;

  beforeEach(async () => {
    sessionsApi = jasmine.createSpyObj('SessionsApiService', ['list', 'create']);
    router = jasmine.createSpyObj('Router', ['navigate']);

    sessionsApi.list.and.returnValue(of(makePagedResult([])));

    await TestBed.configureTestingModule({
      imports: [SessionsListComponent],
      providers: [
        { provide: SessionsApiService, useValue: sessionsApi },
        { provide: Router, useValue: router },
        { provide: ActivatedRoute, useValue: { queryParamMap: of(convertToParamMap({})) } },
      ],
    }).compileComponents();

    fixture = TestBed.createComponent(SessionsListComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  // CA1 — crée une session et navigue vers le détail quand un titre est fourni
  it('CA1 — creates session and navigates to detail when title is provided', () => {
    const created = makeSession({ id: 42, title: 'Nouvelle session' });
    sessionsApi.create.and.returnValue(of(created));

    component.newTitle = 'Nouvelle session';
    component.createSession();

    expect(sessionsApi.create).toHaveBeenCalledWith({ title: 'Nouvelle session' });
    expect(router.navigate).toHaveBeenCalledWith(['/sessions', 42]);
  });

  // CA7 — filtre côté client : 'all' affiche Draft et Validated, 'Draft' n'affiche que Draft
  it('CA7 — shows all non-archived sessions with filter "all" and only Draft with filter "Draft"', () => {
    const sessions: Session[] = [
      makeSession({ id: 1, status: 'Draft' }),
      makeSession({ id: 2, status: 'Validated' }),
      makeSession({ id: 3, status: 'Draft' }),
    ];
    sessionsApi.list.and.returnValue(of(makePagedResult(sessions)));
    component.loadPage(1);
    fixture.detectChanges();

    // Avec le filtre 'all' (défaut) : toutes les 3 sessions sont visibles
    component.filter.set('all');
    expect(component.filteredSessions().length).toBe(3);

    // Avec le filtre 'Draft' : seulement les 2 sessions Draft
    component.filter.set('Draft');
    expect(component.filteredSessions().length).toBe(2);
    expect(component.filteredSessions().every((s) => s.status === 'Draft')).toBeTrue();
  });
});
