import { Params } from '@angular/router';

import { intParam, oneOfParam, textParam } from '../../core/routing/query-params';
import { Availability, SetFilters, SetSort } from './sets.models';

export const DEFAULT_FILTERS: SetFilters = {
  setNumber: '',
  name: '',
  availability: 'all',
  sort: '-added',
  minParts: null,
  maxParts: null,
  page: 1,
};

export const PAGE_SIZE = 24;

const SORTS: readonly SetSort[] = ['-added', 'added', 'name', '-name', 'setNumber', 'parts', '-parts'];
const AVAILABILITIES: readonly Availability[] = ['all', 'available', 'unavailable'];

/** Legge i filtri dalla query string (valori non validi → default). */
export function filtersFromQueryParams(params: Params): SetFilters {
  return {
    setNumber: textParam(params, 'setNumber'),
    name: textParam(params, 'name'),
    availability: oneOfParam(params, 'availability', AVAILABILITIES, DEFAULT_FILTERS.availability),
    sort: oneOfParam(params, 'sort', SORTS, DEFAULT_FILTERS.sort),
    minParts: intParam(params, 'minParts', 0),
    maxParts: intParam(params, 'maxParts', 0),
    page: intParam(params, 'page', 1) ?? 1,
  };
}

/** Query string della pagina: contiene solo i filtri diversi dal default. */
export function filtersToQueryParams(filters: SetFilters): Params {
  return {
    setNumber: filters.setNumber.trim() || null,
    name: filters.name.trim() || null,
    availability: filters.availability === 'all' ? null : filters.availability,
    sort: filters.sort === DEFAULT_FILTERS.sort ? null : filters.sort,
    minParts: filters.minParts,
    maxParts: filters.maxParts,
    page: filters.page === 1 ? null : filters.page,
  };
}

/** Parametri della chiamata GET /api/sets: i filtri vengono applicati lato server. */
export function filtersToApiParams(filters: SetFilters): Record<string, string | number | boolean> {
  const params: Record<string, string | number | boolean> = {
    sort: filters.sort,
    page: filters.page,
    pageSize: PAGE_SIZE,
  };

  if (filters.setNumber.trim()) params['setNumber'] = filters.setNumber.trim();
  if (filters.name.trim()) params['name'] = filters.name.trim();
  if (filters.minParts !== null) params['minParts'] = filters.minParts;
  if (filters.maxParts !== null) params['maxParts'] = filters.maxParts;
  if (filters.availability !== 'all') params['isAvailable'] = filters.availability === 'available';

  return params;
}

export function hasActiveFilters(filters: SetFilters): boolean {
  return (
    filters.setNumber.trim() !== '' ||
    filters.name.trim() !== '' ||
    filters.availability !== 'all' ||
    filters.minParts !== null ||
    filters.maxParts !== null
  );
}
