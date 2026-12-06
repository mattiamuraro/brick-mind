import {
  DEFAULT_FILTERS,
  PAGE_SIZE,
  filtersFromQueryParams,
  filtersToApiParams,
  filtersToQueryParams,
  hasActiveFilters,
} from './set-filters';

describe('set-filters', () => {
  it('senza query string usa i default', () => {
    expect(filtersFromQueryParams({})).toEqual(DEFAULT_FILTERS);
  });

  it('legge i filtri validi dalla query string', () => {
    expect(
      filtersFromQueryParams({
        setNumber: '75192',
        name: 'Falcon',
        availability: 'unavailable',
        sort: '-parts',
        minParts: '100',
        maxParts: '2000',
        page: '3',
      }),
    ).toEqual({
      setNumber: '75192',
      name: 'Falcon',
      availability: 'unavailable',
      sort: '-parts',
      minParts: 100,
      maxParts: 2000,
      page: 3,
    });
  });

  it('scarta valori non validi', () => {
    const filters = filtersFromQueryParams({ availability: 'boh', sort: 'price', minParts: '-5', page: '0' });

    expect(filters.availability).toBe('all');
    expect(filters.sort).toBe('-added');
    expect(filters.minParts).toBeNull();
    expect(filters.page).toBe(1);
  });

  it('la query string contiene solo i valori diversi dal default', () => {
    expect(filtersToQueryParams({ ...DEFAULT_FILTERS, name: ' Falcon ' })).toEqual({
      setNumber: null,
      name: 'Falcon',
      availability: null,
      sort: null,
      minParts: null,
      maxParts: null,
      page: null,
    });
  });

  it('traduce i filtri nei parametri dell\'API', () => {
    expect(
      filtersToApiParams({
        setNumber: ' 75192 ',
        name: '',
        availability: 'available',
        sort: 'name',
        minParts: 0,
        maxParts: 500,
        page: 2,
      }),
    ).toEqual({ setNumber: '75192', isAvailable: true, minParts: 0, maxParts: 500, sort: 'name', page: 2, pageSize: PAGE_SIZE });

    expect(filtersToApiParams({ ...DEFAULT_FILTERS, availability: 'unavailable' })['isAvailable']).toBe(false);
  });

  it('riconosce i filtri attivi (l\'ordinamento non è un filtro)', () => {
    expect(hasActiveFilters({ ...DEFAULT_FILTERS, sort: 'name' })).toBe(false);
    expect(hasActiveFilters({ ...DEFAULT_FILTERS, maxParts: 10 })).toBe(true);
  });
});
