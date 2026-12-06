import { Params } from '@angular/router';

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

function toInt(value: unknown, min: number): number | null {
  const parsed = typeof value === 'string' && value !== '' ? Number(value) : NaN;
  return Number.isInteger(parsed) && parsed >= min ? parsed : null;
}

/** Legge i filtri dalla query string (valori non validi → default). */
export function filtersFromQueryParams(params: Params): SetFilters {
  const sort = params['sort'];
  const availability = params['availability'];

  return {
    setNumber: typeof params['setNumber'] === 'string' ? params['setNumber'] : '',
    name: typeof params['name'] === 'string' ? params['name'] : '',
    availability: AVAILABILITIES.includes(availability) ? availability : DEFAULT_FILTERS.availability,
    sort: SORTS.includes(sort) ? sort : DEFAULT_FILTERS.sort,
    minParts: toInt(params['minParts'], 0),
    maxParts: toInt(params['maxParts'], 0),
    page: toInt(params['page'], 1) ?? 1,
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
