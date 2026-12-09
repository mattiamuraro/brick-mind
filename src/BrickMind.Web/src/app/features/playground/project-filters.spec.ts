import {
  DEFAULT_PROJECT_FILTERS,
  PROJECT_PAGE_SIZE,
  hasActiveProjectFilters,
  projectFiltersFromQueryParams,
  projectFiltersToApiParams,
  projectFiltersToQueryParams,
} from './project-filters';

describe('project-filters', () => {
  it('query string vuota: filtri di default', () => {
    expect(projectFiltersFromQueryParams({})).toEqual(DEFAULT_PROJECT_FILTERS);
  });

  it('legge i filtri validi dalla query string', () => {
    expect(projectFiltersFromQueryParams({ title: 'faro', status: 'draft', sort: 'title', page: '3' })).toEqual({
      title: 'faro',
      status: 'draft',
      sort: 'title',
      page: 3,
    });
  });

  it('valori non validi tornano al default', () => {
    expect(projectFiltersFromQueryParams({ status: 'archived', sort: 'random', page: '0' })).toEqual(
      DEFAULT_PROJECT_FILTERS,
    );
    expect(projectFiltersFromQueryParams({ page: '1.5' }).page).toBe(1);
  });

  it('la query string contiene solo i filtri diversi dal default', () => {
    expect(projectFiltersToQueryParams(DEFAULT_PROJECT_FILTERS)).toEqual({
      title: null,
      status: null,
      sort: null,
      page: null,
    });
    expect(projectFiltersToQueryParams({ title: ' faro ', status: 'completed', sort: '-parts', page: 2 })).toEqual({
      title: 'faro',
      status: 'completed',
      sort: '-parts',
      page: 2,
    });
  });

  it('parametri API: sempre ordinamento e paginazione, filtri solo se attivi', () => {
    expect(projectFiltersToApiParams(DEFAULT_PROJECT_FILTERS)).toEqual({
      sort: '-updated',
      page: 1,
      pageSize: PROJECT_PAGE_SIZE,
    });
    expect(projectFiltersToApiParams({ title: ' faro ', status: 'ideation', sort: 'title', page: 2 })).toEqual({
      sort: 'title',
      page: 2,
      pageSize: PROJECT_PAGE_SIZE,
      title: 'faro',
      status: 'ideation',
    });
  });

  it('filtri attivi: titolo o stato, non l\'ordinamento', () => {
    expect(hasActiveProjectFilters(DEFAULT_PROJECT_FILTERS)).toBe(false);
    expect(hasActiveProjectFilters({ ...DEFAULT_PROJECT_FILTERS, sort: 'title' })).toBe(false);
    expect(hasActiveProjectFilters({ ...DEFAULT_PROJECT_FILTERS, title: '  ' })).toBe(false);
    expect(hasActiveProjectFilters({ ...DEFAULT_PROJECT_FILTERS, title: 'x' })).toBe(true);
    expect(hasActiveProjectFilters({ ...DEFAULT_PROJECT_FILTERS, status: 'draft' })).toBe(true);
  });
});
