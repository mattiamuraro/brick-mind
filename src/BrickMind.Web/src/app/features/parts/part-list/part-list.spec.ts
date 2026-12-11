import { registerLocaleData } from '@angular/common';
import { provideHttpClient } from '@angular/common/http';
import {
  HttpTestingController,
  TestRequest,
  provideHttpClientTesting,
} from '@angular/common/http/testing';
import localeIt from '@angular/common/locales/it';
import { LOCALE_ID } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { Router, provideRouter } from '@angular/router';

import { PartScanner } from '../part-scanner/part-scanner';
import { partItem, partList } from '../testing';
import { PART_VIEW_MODE_STORAGE_KEY, PartList } from './part-list';

const DEBOUNCE_WAIT_MS = 350;
const wait = (ms: number) => new Promise((resolve) => setTimeout(resolve, ms));

describe('PartList', () => {
  let fixture: ComponentFixture<PartList>;
  let http: HttpTestingController;
  let element: HTMLElement;

  beforeEach(async () => {
    registerLocaleData(localeIt);
    localStorage.removeItem(PART_VIEW_MODE_STORAGE_KEY);

    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: LOCALE_ID, useValue: 'it' },
      ],
    });
    vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);

    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(PartList);
    element = fixture.nativeElement;
    fixture.detectChanges();

    http.expectOne('/api/parts/categories').flush([
      { id: 11, name: 'Bricks', partCount: 1200 },
      { id: 14, name: 'Plates', partCount: 900 },
    ]);
  });

  afterEach(() => http.verify());

  const expectList = (): TestRequest => http.expectOne((req) => req.url === '/api/parts');

  const defaultItems = () => [
    partItem({ ownedQuantity: 14 }),
    partItem({
      partNumber: '3062a',
      name: 'Brick Round 1 x 1',
      yearFrom: 1963,
      yearTo: 1982,
      status: 'retired',
    }),
  ];

  const flushList = async (request: TestRequest, items = defaultItems(), overrides = {}) => {
    request.flush(partList(items, overrides));
    await fixture.whenStable();
  };

  it('carica la prima pagina dei più diffusi e mostra le categorie nel filtro', async () => {
    const request = expectList();

    expect(request.request.params.get('sort')).toBe('popular');
    expect(request.request.params.get('pageSize')).toBe('48');
    expect(request.request.params.has('owned')).toBe(false);

    await flushList(request);

    const options = Array.from(element.querySelectorAll('#filter-category option')).map((o) =>
      o.textContent?.trim(),
    );
    expect(options).toEqual(['Tutte', 'Bricks (1.200)', 'Plates (900)']);
  });

  it('mostra stato, anni, quantità posseduta e il link al dettaglio', async () => {
    await flushList(expectList());

    const rows = element.querySelectorAll('tbody tr');
    expect(rows.length).toBe(2);
    expect(rows[0].querySelector('a')?.getAttribute('href')).toBe('/parts/3001');
    expect(rows[0].textContent).toContain('1958–2026');
    expect(rows[0].textContent).toContain('In produzione');
    expect(rows[0].textContent).toContain('14');
    expect(rows[1].textContent).toContain('Fuori produzione');
    expect(element.querySelector('[role="status"]')?.textContent).toContain('2 pezzi');
    expect(element.querySelector('.catalog-note')?.textContent).toContain(
      'Catalogo Rebrickable di 65.060 pezzi',
    );
  });

  it('filtra lato server per testo, stato, categoria e posseduti', async () => {
    await flushList(expectList());

    const search = element.querySelector<HTMLInputElement>('#filter-search')!;
    search.value = 'tile';
    search.dispatchEvent(new Event('input'));
    element.querySelector<HTMLInputElement>('input[value="retired"]')!.click();
    const category = element.querySelector<HTMLSelectElement>('#filter-category')!;
    category.value = '14';
    category.dispatchEvent(new Event('change'));
    element.querySelector<HTMLInputElement>('input[type="checkbox"]')!.click();

    await wait(DEBOUNCE_WAIT_MS);
    const request = expectList();

    expect(request.request.params.get('search')).toBe('tile');
    expect(request.request.params.get('status')).toBe('retired');
    expect(request.request.params.get('categoryId')).toBe('14');
    expect(request.request.params.get('owned')).toBe('true');
    expect(request.request.params.get('page')).toBe('1');
    await flushList(request, []);

    expect(element.querySelector('.empty-state')?.textContent).toContain(
      'Nessun pezzo corrisponde ai filtri',
    );
  });

  it('cerca il nome riconosciuto da una foto azzerando gli altri filtri', async () => {
    await flushList(expectList());
    element.querySelector<HTMLInputElement>('input[value="retired"]')!.click();
    await wait(DEBOUNCE_WAIT_MS);
    await flushList(expectList());

    const scanner = fixture.debugElement.query(By.directive(PartScanner));
    (scanner.componentInstance as PartScanner).search.emit('Brick 2 x 4');
    await wait(DEBOUNCE_WAIT_MS);
    const request = expectList();

    expect(element.querySelector<HTMLInputElement>('#filter-search')!.value).toBe('Brick 2 x 4');
    expect(request.request.params.get('search')).toBe('Brick 2 x 4');
    expect(request.request.params.has('status')).toBe(false);
    await flushList(request);
  });

  it('spiega che il catalogo è in importazione se non è ancora stato scaricato', async () => {
    await flushList(expectList(), [], {
      catalog: {
        source: 'Rebrickable',
        lastImportedUtc: null,
        partCount: 0,
        lastImportFailed: false,
      },
    });

    expect(element.querySelector('.empty-state')?.textContent).toContain('in fase di importazione');
  });

  it('passa alla griglia e ricorda la scelta', async () => {
    await flushList(expectList());

    const gridButton = Array.from(
      element.querySelectorAll<HTMLButtonElement>('.view-toggle button'),
    ).find((b) => b.textContent?.includes('Griglia'))!;
    gridButton.click();
    await fixture.whenStable();

    expect(element.querySelector('table')).toBeNull();
    expect(element.querySelectorAll('.parts-grid .part-card').length).toBe(2);
    expect(element.querySelector('.owned-count')?.textContent).toContain('Ne possiedi 14');
    expect(localStorage.getItem(PART_VIEW_MODE_STORAGE_KEY)).toBe('grid');
  });

  it('pagina i risultati', async () => {
    await flushList(expectList(), defaultItems(), { totalCount: 120 });

    const next = Array.from(element.querySelectorAll<HTMLButtonElement>('.pagination button')).find(
      (b) => b.textContent?.includes('Successiva'),
    )!;
    next.click();
    TestBed.tick();

    const request = expectList();
    expect(request.request.params.get('page')).toBe('2');
    await flushList(request, defaultItems(), { totalCount: 120, page: 2 });
  });
});
