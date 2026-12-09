import { Params } from '@angular/router';

import { ProjectFilters, ProjectSort, ProjectStatus, ProjectStatusFilter } from './playground.models';

export const DEFAULT_PROJECT_FILTERS: ProjectFilters = {
  title: '',
  status: 'all',
  sort: '-updated',
  page: 1,
};

export const PROJECT_PAGE_SIZE = 24;

const SORTS: readonly ProjectSort[] = ['-updated', 'updated', '-created', 'title', '-title', 'parts', '-parts'];
const STATUSES: readonly ProjectStatusFilter[] = ['all', 'ideation', 'draft', 'completed', 'working', 'failed'];

export const STATUS_LABELS: Record<ProjectStatus, string> = {
  ideation: 'In ideazione',
  draft: 'Bozza',
  completed: 'Completo',
};

/** Legge i filtri dalla query string (valori non validi → default). */
export function projectFiltersFromQueryParams(params: Params): ProjectFilters {
  const sort = params['sort'];
  const status = params['status'];
  const page = Number(params['page']);

  return {
    title: typeof params['title'] === 'string' ? params['title'] : '',
    status: STATUSES.includes(status) ? status : DEFAULT_PROJECT_FILTERS.status,
    sort: SORTS.includes(sort) ? sort : DEFAULT_PROJECT_FILTERS.sort,
    page: Number.isInteger(page) && page >= 1 ? page : 1,
  };
}

/** Query string della pagina: contiene solo i filtri diversi dal default. */
export function projectFiltersToQueryParams(filters: ProjectFilters): Params {
  return {
    title: filters.title.trim() || null,
    status: filters.status === 'all' ? null : filters.status,
    sort: filters.sort === DEFAULT_PROJECT_FILTERS.sort ? null : filters.sort,
    page: filters.page === 1 ? null : filters.page,
  };
}

/** Parametri della chiamata GET /api/playground/projects: i filtri vengono applicati lato server. */
export function projectFiltersToApiParams(filters: ProjectFilters): Record<string, string | number> {
  const params: Record<string, string | number> = {
    sort: filters.sort,
    page: filters.page,
    pageSize: PROJECT_PAGE_SIZE,
  };

  if (filters.title.trim()) params['title'] = filters.title.trim();
  if (filters.status !== 'all') params['status'] = filters.status;

  return params;
}

export function hasActiveProjectFilters(filters: ProjectFilters): boolean {
  return filters.title.trim() !== '' || filters.status !== 'all';
}
