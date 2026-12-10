import { Routes } from '@angular/router';

/** Pagine del Playground (montate sotto /playground). */
export const PLAYGROUND_ROUTES: Routes = [
  {
    path: '',
    title: 'Playground · BrickMind',
    loadComponent: () => import('./project-list/project-list').then((m) => m.ProjectList),
  },
  {
    path: 'new',
    title: 'Nuovo progetto · BrickMind',
    loadComponent: () => import('./new-project/new-project').then((m) => m.NewProject),
  },
  {
    path: ':id',
    title: 'Progetto · BrickMind',
    loadComponent: () => import('./project-workspace/project-workspace').then((m) => m.ProjectWorkspace),
  },
];
