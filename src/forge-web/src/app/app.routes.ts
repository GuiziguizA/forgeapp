import { Routes } from '@angular/router';

export const routes: Routes = [
  {
    path: '',
    redirectTo: 'sessions',
    pathMatch: 'full',
  },
  {
    path: 'sessions',
    loadComponent: () =>
      import('./features/sessions-list/sessions-list.component').then(
        (m) => m.SessionsListComponent,
      ),
  },
  {
    path: 'sessions/:id',
    loadComponent: () =>
      import('./features/session-detail/session-detail.component').then(
        (m) => m.SessionDetailComponent,
      ),
  },
  {
    path: 'sessions/:id/versions',
    loadComponent: () =>
      import('./features/spec-versions/spec-versions.component').then(
        (m) => m.SpecVersionsComponent,
      ),
  },
  {
    path: '**',
    redirectTo: 'sessions',
  },
];
