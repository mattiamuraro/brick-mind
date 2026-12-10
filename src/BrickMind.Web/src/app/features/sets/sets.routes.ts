import { Routes } from '@angular/router';

/** Pagine dei set dell'utente (montate sotto /sets). */
export const SETS_ROUTES: Routes = [
  {
    path: '',
    title: 'I miei set · BrickMind',
    loadComponent: () => import('./set-list/set-list').then((m) => m.SetList),
  },
  {
    path: 'new',
    title: 'Registra un set · BrickMind',
    loadComponent: () => import('./set-detail/set-detail').then((m) => m.SetDetail),
  },
  {
    path: ':id',
    title: 'Dettaglio set · BrickMind',
    loadComponent: () => import('./set-detail/set-detail').then((m) => m.SetDetail),
  },
];
