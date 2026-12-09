import { registerLocaleData } from '@angular/common';
import { HttpErrorResponse, provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import localeIt from '@angular/common/locales/it';
import { Component, LOCALE_ID, input } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';

import { SetsService } from '../sets.service';
import { catalogSet, recognitionCandidate, userSet } from '../testing';
import { SetPriceComparison } from '../shared/set-price-comparison';
import { SET_NUMBER_PATTERN, SetDetail } from './set-detail';

/** Il confronto prezzi carica i dati in autonomia ed è testato a parte: qui basta sapere che viene mostrato. */
@Component({ selector: 'bm-set-price-comparison', template: '' })
class PriceComparisonStub {
  readonly setNumber = input.required<string>();
  readonly retired = input(false);
}

describe('SetDetail', () => {
  let fixture: ComponentFixture<SetDetail>;
  let element: HTMLElement;
  let http: HttpTestingController;
  let navigate: ReturnType<typeof vi.spyOn>;
  let service: { lookup: ReturnType<typeof vi.fn>; recognize: ReturnType<typeof vi.fn>; create: ReturnType<typeof vi.fn>; update: ReturnType<typeof vi.fn>; delete: ReturnType<typeof vi.fn> };

  beforeEach(() => {
    registerLocaleData(localeIt);
    service = {
      lookup: vi.fn().mockResolvedValue(catalogSet()),
      recognize: vi.fn().mockResolvedValue({ candidates: [recognitionCandidate()], unmatched: [], description: null }),
      create: vi.fn().mockResolvedValue(userSet({ id: 'new-id' })),
      update: vi.fn().mockImplementation((_id, req) => Promise.resolve(userSet({ quantity: req.quantity, notes: req.notes }))),
      delete: vi.fn().mockResolvedValue(undefined),
    };

    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: LOCALE_ID, useValue: 'it' },
        { provide: SetsService, useValue: service },
      ],
    });
    TestBed.overrideComponent(SetDetail, {
      remove: { imports: [SetPriceComparison] },
      add: { imports: [PriceComparisonStub] },
    });
    navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(SetDetail);
    element = fixture.nativeElement;
  });

  afterEach(() => http.verify());

  const type = (selector: string, value: string) => {
    const input = element.querySelector<HTMLInputElement | HTMLTextAreaElement>(selector)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
  };

  const submit = async (formIndex: number) => {
    element.querySelectorAll('form')[formIndex].dispatchEvent(new Event('submit'));
    await fixture.whenStable();
  };

  const button = (text: string) =>
    Array.from(element.querySelectorAll<HTMLButtonElement>('button')).find((b) => b.textContent?.includes(text))!;

  describe('creazione', () => {
    beforeEach(async () => {
      await fixture.whenStable();
    });

    it('cerca il set e mostra i dati del catalogo', async () => {
      type('#setNumber', '75192');
      await submit(0);

      expect(service.lookup).toHaveBeenCalledWith('75192');
      expect(element.querySelector('.set-name')?.textContent).toContain('Millennium Falcon');
      expect(element.textContent).toContain('Disponibile');
      expect(element.querySelectorAll('.parts-table tbody tr').length).toBe(2);
      expect(element.querySelectorAll('.thumbnails button').length).toBe(2);
    });

    it('mostra il confronto prezzi del set cercato', async () => {
      type('#setNumber', '75192');
      await submit(0);

      const prices = fixture.debugElement.query((d) => d.componentInstance instanceof PriceComparisonStub);
      expect(prices.componentInstance.setNumber()).toBe('75192-1');
    });

    it('non cerca con un numero non valido', async () => {
      type('#setNumber', '75 192');
      await submit(0);

      expect(service.lookup).not.toHaveBeenCalled();
      expect(element.querySelector('#setNumber-hint')?.className).toBe('field-error');
    });

    it('mostra l\'errore se il set non esiste', async () => {
      service.lookup.mockRejectedValue(
        new HttpErrorResponse({ status: 404, error: { detail: 'Il set 99999-1 non esiste nel catalogo.' } }),
      );
      type('#setNumber', '99999');
      await submit(0);

      expect(element.querySelector('[role="alert"]')?.textContent).toContain('non esiste nel catalogo');
    });

    it('aggiunge il set alla collezione e apre il dettaglio', async () => {
      type('#setNumber', '75192');
      await submit(0);
      type('#quantity', '2');
      type('#notes', 'Natale');
      await submit(1);

      expect(service.create).toHaveBeenCalledWith({ setNumber: '75192-1', quantity: 2, notes: 'Natale' });
      expect(navigate).toHaveBeenCalledWith(['/sets', 'new-id'], expect.objectContaining({ replaceUrl: true }));
    });

    it('riconosce il set da foto e chiede conferma prima di salvarlo', async () => {
      const input = element.querySelector<HTMLInputElement>('bm-set-scanner input[type=file]')!;
      Object.defineProperty(input, 'files', { value: [new File([new Uint8Array([1])], 'box.jpg', { type: 'image/jpeg' })] });
      input.dispatchEvent(new Event('change'));
      await fixture.whenStable();
      await fixture.whenStable();

      element.querySelector<HTMLButtonElement>('.candidate button')!.click();
      await fixture.whenStable();

      expect(service.lookup).toHaveBeenCalledWith('75192-1');
      expect(element.querySelector<HTMLInputElement>('#setNumber')!.value).toBe('75192-1');
      expect(element.querySelector('.set-name')?.textContent).toContain('Millennium Falcon');
      // Nulla è salvato finché l'utente non conferma.
      expect(service.create).not.toHaveBeenCalled();

      await submit(1);

      expect(service.create).toHaveBeenCalledWith({ setNumber: '75192-1', quantity: 1, notes: null });
    });

    it("se il set riconosciuto non si carica mostra l'errore e non propone il salvataggio", async () => {
      service.lookup.mockRejectedValue(
        new HttpErrorResponse({ status: 503, error: { detail: 'Il catalogo dei set non è al momento raggiungibile.' } }),
      );
      const input = element.querySelector<HTMLInputElement>('bm-set-scanner input[type=file]')!;
      Object.defineProperty(input, 'files', { value: [new File([new Uint8Array([1])], 'box.jpg', { type: 'image/jpeg' })] });
      input.dispatchEvent(new Event('change'));
      await fixture.whenStable();
      await fixture.whenStable();

      element.querySelector<HTMLButtonElement>('.candidate button')!.click();
      await fixture.whenStable();

      expect(element.querySelector('[role="alert"]')?.textContent).toContain('non è al momento raggiungibile');
      expect(element.querySelector('#details-title')).toBeNull();
      expect(service.create).not.toHaveBeenCalled();
    });
  });

  describe('modifica', () => {
    beforeEach(async () => {
      fixture.componentRef.setInput('id', 'a1');
      fixture.detectChanges();
      http.expectOne('/api/sets/a1').flush(userSet({ quantity: 3, notes: 'Regalo' }));
      await fixture.whenStable();
    });

    it('carica il set e popola il form', () => {
      expect(element.querySelector('h1')?.textContent).toContain('Millennium Falcon');
      expect(element.querySelector<HTMLInputElement>('#quantity')!.value).toBe('3');
      expect(element.querySelector<HTMLTextAreaElement>('#notes')!.value).toBe('Regalo');
      expect(element.querySelector('#setNumber')).toBeNull();
    });

    it('mostra il confronto prezzi del set in collezione', () => {
      const prices = fixture.debugElement.query((d) => d.componentInstance instanceof PriceComparisonStub);
      expect(prices.componentInstance.setNumber()).toBe('75192-1');
      expect(prices.componentInstance.retired()).toBe(false);
    });

    it('salva le modifiche', async () => {
      type('#quantity', '4');
      type('#notes', '');
      await submit(0);

      expect(service.update).toHaveBeenCalledWith('a1', { quantity: 4, notes: null, refreshCatalog: false });
      expect(element.querySelector('[role="status"]')?.textContent).toContain('Modifiche salvate');
    });

    it('non salva una quantità non valida', async () => {
      type('#quantity', '0');
      await submit(0);

      expect(service.update).not.toHaveBeenCalled();
      expect(element.querySelector('#quantity-error')).not.toBeNull();
    });

    it('aggiorna i dati dal catalogo', async () => {
      button('Aggiorna dal catalogo').click();
      await fixture.whenStable();

      expect(service.update).toHaveBeenCalledWith('a1', { quantity: 3, notes: 'Regalo', refreshCatalog: true });
    });

    it('elimina il set dopo conferma', async () => {
      button('Elimina').click();
      await fixture.whenStable();
      expect(service.delete).not.toHaveBeenCalled();

      button('Sì, elimina').click();
      await fixture.whenStable();

      expect(service.delete).toHaveBeenCalledWith('a1');
      expect(navigate).toHaveBeenCalledWith(['/sets']);
    });
  });

  it('set inesistente: messaggio dedicato', async () => {
    fixture.componentRef.setInput('id', 'zzz');
    fixture.detectChanges();
    http.expectOne('/api/sets/zzz').flush(null, { status: 404, statusText: 'Not Found' });
    await fixture.whenStable();

    expect(element.querySelector('[role="alert"]')?.textContent).toContain('non è presente nella tua collezione');
  });

  it.each([
    ['75192', true],
    ['75192-1', true],
    [' 10294-2 ', true],
    ['fig-000001', true],
    ['75 192', false],
    ['75192/1', false],
    ['', false],
  ])('SET_NUMBER_PATTERN valuta "%s" → %s', (value, expected) => {
    expect(SET_NUMBER_PATTERN.test(value)).toBe(expected);
  });
});
