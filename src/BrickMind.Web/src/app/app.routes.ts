import { Routes } from '@angular/router';

import { authGuard, guestGuard } from './core/auth/auth.guards';

export const routes: Routes = [
  {
    path: 'login',
    title: 'Accedi · BrickMind',
    canActivate: [guestGuard],
    loadComponent: () => import('./features/auth/login/login').then((m) => m.Login),
  },
  {
    path: 'register',
    title: 'Registrati · BrickMind',
    canActivate: [guestGuard],
    loadComponent: () => import('./features/auth/register/register').then((m) => m.Register),
  },
  {
    path: '',
    canActivate: [authGuard],
    loadComponent: () => import('./layout/shell/shell').then((m) => m.Shell),
    children: [
      {
        path: 'home',
        title: 'Home · BrickMind',
        loadComponent: () => import('./features/home/home').then((m) => m.Home),
      },
      {
        path: 'sets',
        title: 'I miei set · BrickMind',
        loadComponent: () => import('./features/sets/set-list/set-list').then((m) => m.SetList),
      },
      {
        path: 'sets/new',
        title: 'Registra un set · BrickMind',
        loadComponent: () => import('./features/sets/set-detail/set-detail').then((m) => m.SetDetail),
      },
      {
        path: 'sets/:id',
        title: 'Dettaglio set · BrickMind',
        loadComponent: () => import('./features/sets/set-detail/set-detail').then((m) => m.SetDetail),
      },
      {
        path: 'playground',
        title: 'Playground · BrickMind',
        loadComponent: () => import('./features/playground/project-list/project-list').then((m) => m.ProjectList),
      },
      {
        path: 'playground/new',
        title: 'Nuovo progetto · BrickMind',
        loadComponent: () => import('./features/playground/new-project/new-project').then((m) => m.NewProject),
      },
      {
        path: 'playground/:id',
        title: 'Progetto · BrickMind',
        loadComponent: () =>
          import('./features/playground/project-workspace/project-workspace').then((m) => m.ProjectWorkspace),
      },
      { path: '', pathMatch: 'full', redirectTo: 'home' },
    ],
  },
  { path: '**', redirectTo: '' },
];
