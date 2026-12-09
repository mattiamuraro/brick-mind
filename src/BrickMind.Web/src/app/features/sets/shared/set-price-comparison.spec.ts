import { registerLocaleData } from '@angular/common';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import localeIt from '@angular/common/locales/it';
import { LOCALE_ID } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';

import { SetPriceComparison as PriceComparison } from '../sets.models';
import { priceComparison } from '../testing';
import { SetPriceComparison } from './set-price-comparison';

describe('SetPriceComparison', () => {
  let fixture: ComponentFixture<SetPriceComparison>;
  let element: HTMLElement;
  let http: HttpTestingController;

  beforeEach(() => {
    registerLocaleData(localeIt);
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), { provide: LOCALE_ID, useValue: 'it' }],
    });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(SetPriceComparison);
    element = fixture.nativeElement;
  });

  afterEach(() => http.verify());

  const render = async (prices: PriceComparison, inputs: { retired?: boolean } = {}) => {
    fixture.componentRef.setInput('setNumber', '75192-1');
    if (inputs.retired !== undefined) {
      fixture.componentRef.setInput('retired', inputs.retired);
    }
    fixture.detectChanges();
    http.expectOne('/api/catalog/sets/75192-1/prices').flush(prices);
    await fixture.whenStable();
  };

  const row = (kind: string) => element.querySelector<HTMLElement>(`.price-${kind}`)!;

  it('mostra listino, collezionisti (nuovo e usato) e pezzi sfusi', async () => {
    await render(priceComparison());

    expect(row('retail').textContent).toContain('800,00');
    expect(row('retail').textContent).toContain('LEGO.com (DE)');
    expect(row('collector-new').textContent).toContain('1.000,00');
    expect(row('collector-new').textContent).toContain('12 vendite');
    expect(row('collector-used').textContent).toContain('600,00');
    expect(row('loose').textContent).toContain('1.200,00');
    expect(row('loose').textContent).toContain('di cui 2.000 al prezzo medio');
  });

  it('calcola la differenza rispetto al listino e l\'opzione più conveniente', async () => {
    await render(priceComparison());

    expect(row('collector-new').textContent).toContain('+25% rispetto al listino');
    expect(row('collector-used').textContent).toContain('−25% rispetto al listino');
    expect(row('loose').textContent).toContain('+50% rispetto al listino');
    expect(row('retail').querySelector('.delta')).toBeNull();
    expect(element.querySelector('.summary')?.textContent).toContain('Collezionisti, usato');
  });

  it('dimensiona le barre rispetto al prezzo più alto', async () => {
    await render(priceComparison());

    expect(row('loose').querySelector<HTMLElement>('.bar-fill')!.style.width).toBe('100%');
    expect(row('collector-used').querySelector<HTMLElement>('.bar-fill')!.style.width).toBe('50%');
    expect(element.querySelector('.bar')?.getAttribute('aria-hidden')).toBe('true');
  });

  it('indica i prezzi non disponibili', async () => {
    await render(priceComparison({ retail: null, collector: null }));

    expect(row('retail').textContent).toContain('Non disponibile');
    expect(row('collector-new').textContent).toContain('Nessuna vendita recente');
    expect(row('loose').querySelector('.delta')).toBeNull();
    expect(element.querySelector('.summary')).toBeNull();
    expect(element.querySelector('.disclaimer')?.textContent).toContain('non sono disponibili');
  });

  it('non confronta importi in valute diverse', async () => {
    await render(
      priceComparison({ retail: { amount: 849.99, currency: 'USD', region: 'US', source: 'LEGO.com' } }),
    );

    expect(row('retail').textContent).toContain('849,99');
    expect(row('retail').querySelector('.bar')).toBeNull();
    expect(row('loose').querySelector('.delta')).toBeNull();
  });

  it('per i set fuori produzione suggerisce il prezzo dei collezionisti', async () => {
    await render(priceComparison(), { retired: true });

    expect(element.querySelector('.hint')?.textContent).toContain('fuori produzione');
    expect(row('retail').textContent).toContain('Ultimo prezzo di listino');
  });

  it('mostra un errore con possibilità di riprovare', async () => {
    fixture.componentRef.setInput('setNumber', '75192-1');
    fixture.detectChanges();
    http.expectOne('/api/catalog/sets/75192-1/prices').flush(null, { status: 503, statusText: 'Unavailable' });
    await fixture.whenStable();

    expect(element.querySelector('[role="alert"]')?.textContent).toContain('Impossibile caricare i prezzi');

    element.querySelector<HTMLButtonElement>('button')!.click();
    fixture.detectChanges();
    http.expectOne('/api/catalog/sets/75192-1/prices').flush(priceComparison());
    await fixture.whenStable();

    expect(element.querySelector('[role="alert"]')).toBeNull();
    expect(row('loose')).not.toBeNull();
  });
});
