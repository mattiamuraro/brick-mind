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
        loadChildren: () => import('./features/sets/sets.routes').then((m) => m.SETS_ROUTES),
      },
      {
        path: 'parts',
        loadChildren: () => import('./features/parts/parts.routes').then((m) => m.PARTS_ROUTES),
      },
      {
        path: 'playground',
        loadChildren: () => import('./features/playground/playground.routes').then((m) => m.PLAYGROUND_ROUTES),
      },
      { path: '', pathMatch: 'full', redirectTo: 'home' },
    ],
  },
  { path: '**', redirectTo: '' },
];
