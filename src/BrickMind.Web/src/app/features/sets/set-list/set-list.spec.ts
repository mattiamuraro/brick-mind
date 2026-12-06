import { registerLocaleData } from '@angular/common';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import localeIt from '@angular/common/locales/it';
import { LOCALE_ID } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';

import { listItem, setList } from '../testing';
import { SetList, VIEW_MODE_STORAGE_KEY } from './set-list';

const DEBOUNCE_WAIT_MS = 350;
const wait = (ms: number) => new Promise((resolve) => setTimeout(resolve, ms));

describe('SetList', () => {
  let fixture: ComponentFixture<SetList>;
  let http: HttpTestingController;
  let element: HTMLElement;

  beforeEach(async () => {
    registerLocaleData(localeIt);
    localStorage.removeItem(VIEW_MODE_STORAGE_KEY);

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
    fixture = TestBed.createComponent(SetList);
    element = fixture.nativeElement;
    fixture.detectChanges();
  });

  afterEach(() => http.verify());

  const expectList = (): TestRequest => http.expectOne((req) => req.url === '/api/sets');

  const flushList = async (request: TestRequest, items = [listItem(), listItem({ id: 'b2', name: 'Castle', isAvailable: false })]) => {
    request.flush(setList(items));
    await fixture.whenStable();
  };

  const type = (selector: string, value: string) => {
    const input = element.querySelector<HTMLInputElement>(selector)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
  };

  it('carica la prima pagina con l\'ordinamento di default', async () => {
    const request = expectList();

    expect(request.request.params.get('sort')).toBe('-added');
    expect(request.request.params.get('page')).toBe('1');
    expect(request.request.params.get('pageSize')).toBe('24');
    expect(request.request.params.has('name')).toBe(false);

    await flushList(request);
  });

  it('mostra l\'elenco testuale con icona, link al dettaglio e disponibilità', async () => {
    await flushList(expectList());

    const rows = element.querySelectorAll('tbody tr');
    expect(rows.length).toBe(2);
    expect(rows[0].querySelector('a')?.getAttribute('href')).toBe('/sets/a1');
    expect(rows[0].textContent).toContain('7.541');
    expect(rows[1].textContent).toContain('Fuori produzione');
    expect(element.querySelector('[role="status"]')?.textContent).toContain('2 set');
  });

  it('passa alla griglia e ricorda la scelta', async () => {
    await flushList(expectList());

    const gridButton = Array.from(element.querySelectorAll<HTMLButtonElement>('.view-toggle button')).find((b) =>
      b.textContent?.includes('Griglia'),
    )!;
    gridButton.click();
    await fixture.whenStable();

    expect(gridButton.getAttribute('aria-pressed')).toBe('true');
    expect(element.querySelector('table')).toBeNull();
    expect(element.querySelectorAll('.sets-grid .set-card').length).toBe(2);
    expect(localStorage.getItem(VIEW_MODE_STORAGE_KEY)).toBe('grid');
  });

  it('invia i filtri al server', async () => {
    await flushList(expectList());

    type('#filter-name', 'falcon');
    type('#filter-set-number', '751');
    element.querySelector<HTMLInputElement>('input[value="unavailable"]')!.click();
    await wait(DEBOUNCE_WAIT_MS);
    // Non usare whenStable qui: attenderebbe la richiesta HTTP ancora aperta.
    TestBed.tick();

    const request = expectList();
    expect(request.request.params.get('name')).toBe('falcon');
    expect(request.request.params.get('setNumber')).toBe('751');
    expect(request.request.params.get('isAvailable')).toBe('false');
    await flushList(request, []);

    expect(element.textContent).toContain('Nessun set corrisponde ai filtri');
  });

  it('mostra lo slider dei pezzi con i limiti della collezione', async () => {
    await flushList(expectList());

    const ranges = element.querySelectorAll<HTMLInputElement>('input[type="range"]');
    expect(ranges.length).toBe(2);
    expect(ranges[0].min).toBe('100');
    expect(ranges[0].max).toBe('8000');
  });

  it('collezione vuota: invita a registrare il primo set', async () => {
    await flushList(expectList(), []);

    expect(element.querySelector('input[type="range"]')).toBeNull();
    expect(element.querySelector('.empty-state a')?.getAttribute('href')).toBe('/sets/new');
  });

  it('pagina successiva', async () => {
    expectList().flush(setList([listItem()], { totalCount: 60 }));
    await fixture.whenStable();

    expect(element.textContent).toContain('Pagina 1 di 3');
    Array.from(element.querySelectorAll<HTMLButtonElement>('.pagination button'))
      .find((b) => b.textContent?.includes('Successiva'))!
      .click();
    TestBed.tick();

    const next = expectList();
    expect(next.request.params.get('page')).toBe('2');
    next.flush(setList([listItem()], { totalCount: 60, page: 2 }));
  });

  it('mostra un errore e consente di riprovare', async () => {
    expectList().flush(null, { status: 500, statusText: 'Error' });
    await fixture.whenStable();

    expect(element.querySelector('[role="alert"]')?.textContent).toContain('Impossibile caricare');
    element.querySelector<HTMLButtonElement>('.results button')!.click();
    TestBed.tick();
    await flushList(expectList());

    expect(element.querySelectorAll('tbody tr').length).toBe(2);
  });
});
