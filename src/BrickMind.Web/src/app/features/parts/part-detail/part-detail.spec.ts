import { registerLocaleData } from '@angular/common';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import localeIt from '@angular/common/locales/it';
import { LOCALE_ID } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';

import { partDetails } from '../testing';
import { PartDetail, applyOwned } from './part-detail';

describe('PartDetail', () => {
  let fixture: ComponentFixture<PartDetail>;
  let http: HttpTestingController;
  let element: HTMLElement;

  beforeEach(async () => {
    registerLocaleData(localeIt);
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: LOCALE_ID, useValue: 'it' },
      ],
    });

    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(PartDetail);
    fixture.componentRef.setInput('partNumber', '3001');
    element = fixture.nativeElement;
    fixture.detectChanges();
  });

  afterEach(() => http.verify());

  const load = async (details = partDetails()) => {
    http.expectOne('/api/parts/3001').flush(details);
    await fixture.whenStable();
  };

  const rowOf = (colorName: string) =>
    Array.from(element.querySelectorAll('tbody tr')).find((r) =>
      r.querySelector('th')?.textContent?.includes(colorName),
    )!;

  it('mostra i dati del pezzo, i posseduti, dimensioni e peso', async () => {
    await load();

    expect(element.querySelector('h1')?.textContent).toContain('Brick 2 x 4');
    expect(element.querySelector('.owned-total')?.textContent).toContain('8');
    const physical = element.querySelector(
      'section[aria-labelledby="physical-title"]',
    )!.textContent!;
    expect(physical).toContain('2 × 4 stud');
    expect(physical).toContain('16 × 32 mm');
    expect(physical).toContain('9,6 mm');
    expect(physical).toContain('2,32 g');
    expect(physical).toContain('Catalogo BrickLink');
    expect(physical).not.toContain('approssimati');
  });

  it('segnala quando dimensioni e peso sono stimati', async () => {
    await load(
      partDetails({
        physical: {
          ...partDetails().physical!,
          source: 'Stima dal nome del pezzo',
          isEstimate: true,
        },
      }),
    );

    expect(
      element.querySelector('section[aria-labelledby="physical-title"]')?.textContent,
    ).toContain('approssimati');
  });

  it('mostra per ogni colore la disponibilità sugli store ufficiali con il link a Pick a Brick', async () => {
    await load();

    const red = rowOf('Red');
    expect(red.textContent).toContain('Probabilmente disponibile');
    expect(red.querySelector<HTMLAnchorElement>('a[href*="pick-a-brick"]')?.href).toContain(
      'query=300121',
    );

    const gray = rowOf('Light Gray');
    expect(gray.textContent).toContain('Non più venduto');
    expect(gray.textContent).toContain('1958–2003');
    expect(gray.querySelector('a[href*="pick-a-brick"]')).toBeNull();
  });

  it('carica le offerte dei venditori terzi solo quando richieste', async () => {
    await load();
    http.expectNone((req) => req.url.includes('/market'));

    rowOf('Red').querySelector<HTMLButtonElement>('button[aria-controls="part-market"]')!.click();
    TestBed.tick();

    http.expectOne('/api/parts/3001/colors/4/market').flush({
      partNumber: '3001',
      colorId: 4,
      configured: true,
      availability: {
        new: { lots: 120, quantity: 4500, averagePrice: 0.183, minPrice: 0.05 },
        used: null,
        currency: 'EUR',
        source: 'BrickLink (offerte attive)',
      },
      url: 'https://www.bricklink.com/v2/catalog/catalogitem.page?P=3001#T=S&C=5',
    });
    await fixture.whenStable();

    const market = element.querySelector('bm-part-market')!.textContent!;
    expect(market).toContain('4.500 pezzi in 120 inserzioni');
    expect(market).toContain('0,183');
    expect(market).toContain('Nessuna offerta');
  });

  it('salva i pezzi sfusi di un colore e aggiorna i totali', async () => {
    await load();

    const red = rowOf('Red');
    const input = red.querySelector<HTMLInputElement>('input[type="number"]')!;
    input.value = '10';
    red.querySelector('form')!.dispatchEvent(new Event('submit'));

    const request = http.expectOne('/api/parts/3001/colors/4/loose');
    expect(request.request.method).toBe('PUT');
    expect(request.request.body).toEqual({ quantity: 10 });
    request.flush({ partNumber: '3001', colorId: 4, owned: { inSets: 6, loose: 10, total: 16 } });
    await fixture.whenStable();

    expect(element.querySelector('.owned-total')?.textContent).toContain('16');
    expect(rowOf('Red').querySelector('.total')?.textContent).toContain('16');
    expect(element.querySelector('.alert-success')?.textContent).toContain(
      'Pezzi sfusi in Red aggiornati',
    );
  });

  it('rifiuta una quantità non valida senza chiamare il server', async () => {
    await load();

    const red = rowOf('Red');
    red.querySelector<HTMLInputElement>('input[type="number"]')!.value = '-3';
    red.querySelector('form')!.dispatchEvent(new Event('submit'));
    await fixture.whenStable();

    http.expectNone('/api/parts/3001/colors/4/loose');
    expect(element.querySelector('[role="alert"]')?.textContent).toContain(
      'numero intero tra 0 e 99999',
    );
  });

  it('mostra un messaggio se il pezzo non esiste', async () => {
    http
      .expectOne('/api/parts/3001')
      .flush({ title: 'Risorsa non trovata' }, { status: 404, statusText: 'Not Found' });
    await fixture.whenStable();

    expect(element.querySelector('h1')?.textContent).toContain('Pezzo non trovato');
  });
});

describe('applyOwned', () => {
  it('sostituisce il posseduto del colore e ricalcola i totali del pezzo', () => {
    const original = partDetails();
    const updated = applyOwned(original, 7, { inSets: 0, loose: 3, total: 3 });

    expect(updated.owned).toEqual({ inSets: 6, loose: 5, total: 11 });
    expect(updated.colors.find((c) => c.colorId === 7)?.owned).toEqual({
      inSets: 0,
      loose: 3,
      total: 3,
    });
    expect(original.colors.find((c) => c.colorId === 7)?.owned.loose).toBe(0);
  });
});
