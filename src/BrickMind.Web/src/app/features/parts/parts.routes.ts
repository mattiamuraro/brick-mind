import { Routes } from '@angular/router';

/** Inventario dei pezzi (montato sotto /parts). */
export const PARTS_ROUTES: Routes = [
  {
    path: '',
    title: 'Pezzi · BrickMind',
    loadComponent: () => import('./part-list/part-list').then((m) => m.PartList),
  },
  {
    path: ':partNumber',
    title: 'Dettaglio pezzo · BrickMind',
    loadComponent: () => import('./part-detail/part-detail').then((m) => m.PartDetail),
  },
];
