import { Params } from '@angular/router';

import { intParam, oneOfParam, textParam } from '../../core/routing/query-params';
import { PartFilters, PartSort, PartStatusFilter } from './parts.models';

export const DEFAULT_PART_FILTERS: PartFilters = {
  search: '',
  categoryId: null,
  status: 'all',
  owned: false,
  sort: 'popular',
  page: 1,
};

export const PART_PAGE_SIZE = 48;

const SORTS: readonly PartSort[] = ['popular', 'name', '-name', 'partNumber', 'newest', 'oldest'];
const STATUSES: readonly PartStatusFilter[] = ['all', 'inProduction', 'retired', 'unknown'];

/** Legge i filtri dalla query string (valori non validi → default). */
export function partFiltersFromQueryParams(params: Params): PartFilters {
  return {
    search: textParam(params, 'search'),
    categoryId: intParam(params, 'category', 0),
    status: oneOfParam(params, 'status', STATUSES, DEFAULT_PART_FILTERS.status),
    owned: params['owned'] === 'true',
    sort: oneOfParam(params, 'sort', SORTS, DEFAULT_PART_FILTERS.sort),
    page: intParam(params, 'page', 1) ?? 1,
  };
}

/** Query string della pagina: contiene solo i filtri diversi dal default. */
export function partFiltersToQueryParams(filters: PartFilters): Params {
  return {
    search: filters.search.trim() || null,
    category: filters.categoryId,
    status: filters.status === 'all' ? null : filters.status,
    owned: filters.owned ? 'true' : null,
    sort: filters.sort === DEFAULT_PART_FILTERS.sort ? null : filters.sort,
    page: filters.page === 1 ? null : filters.page,
  };
}

/** Parametri della chiamata GET /api/parts: i filtri vengono applicati lato server. */
export function partFiltersToApiParams(
  filters: PartFilters,
): Record<string, string | number | boolean> {
  const params: Record<string, string | number | boolean> = {
    sort: filters.sort,
    page: filters.page,
    pageSize: PART_PAGE_SIZE,
  };

  if (filters.search.trim()) params['search'] = filters.search.trim();
  if (filters.categoryId !== null) params['categoryId'] = filters.categoryId;
  if (filters.status !== 'all') params['status'] = filters.status;
  if (filters.owned) params['owned'] = true;

  return params;
}

export function hasActivePartFilters(filters: PartFilters): boolean {
  return (
    filters.search.trim() !== '' ||
    filters.categoryId !== null ||
    filters.status !== 'all' ||
    filters.owned
  );
}
