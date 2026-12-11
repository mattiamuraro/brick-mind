import {
  DEFAULT_PART_FILTERS,
  hasActivePartFilters,
  partFiltersFromQueryParams,
  partFiltersToApiParams,
  partFiltersToQueryParams,
} from './part-filters';

describe('part-filters', () => {
  it('legge i filtri dalla query string ignorando i valori non validi', () => {
    expect(
      partFiltersFromQueryParams({
        search: '3001',
        category: '11',
        status: 'retired',
        owned: 'true',
        sort: 'newest',
        page: '3',
      }),
    ).toEqual({
      search: '3001',
      categoryId: 11,
      status: 'retired',
      owned: true,
      sort: 'newest',
      page: 3,
    });

    expect(
      partFiltersFromQueryParams({
        category: 'x',
        status: 'lost',
        owned: 'yes',
        sort: 'random',
        page: '0',
      }),
    ).toEqual(DEFAULT_PART_FILTERS);
  });

  it('scrive nella query string solo i filtri diversi dal default', () => {
    expect(partFiltersToQueryParams(DEFAULT_PART_FILTERS)).toEqual({
      search: null,
      category: null,
      status: null,
      owned: null,
      sort: null,
      page: null,
    });

    expect(
      partFiltersToQueryParams({
        ...DEFAULT_PART_FILTERS,
        search: ' tile ',
        categoryId: 19,
        owned: true,
        page: 2,
      }),
    ).toEqual({ search: 'tile', category: 19, status: null, owned: 'true', sort: null, page: 2 });
  });

  it('prepara i parametri della chiamata API', () => {
    expect(partFiltersToApiParams(DEFAULT_PART_FILTERS)).toEqual({
      sort: 'popular',
      page: 1,
      pageSize: 48,
    });

    expect(
      partFiltersToApiParams({
        search: ' brick ',
        categoryId: 11,
        status: 'inProduction',
        owned: true,
        sort: 'name',
        page: 2,
      }),
    ).toEqual({
      sort: 'name',
      page: 2,
      pageSize: 48,
      search: 'brick',
      categoryId: 11,
      status: 'inProduction',
      owned: true,
    });
  });

  it("considera attivi i filtri ma non l'ordinamento", () => {
    expect(hasActivePartFilters({ ...DEFAULT_PART_FILTERS, sort: 'name' })).toBe(false);
    expect(hasActivePartFilters({ ...DEFAULT_PART_FILTERS, owned: true })).toBe(true);
    expect(hasActivePartFilters({ ...DEFAULT_PART_FILTERS, categoryId: 3 })).toBe(true);
  });
});
