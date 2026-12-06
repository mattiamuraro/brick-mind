import { registerLocaleData } from '@angular/common';
import localeIt from '@angular/common/locales/it';
import { LOCALE_ID } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';

import { CatalogSetPart } from '../sets.models';
import { catalogSet } from '../testing';
import { INITIAL_PARTS_ROWS, SetCatalogView } from './set-catalog-view';

function parts(count: number): CatalogSetPart[] {
  return Array.from({ length: count }, (_, i) => ({
    partNumber: `p${i}`,
    name: `Part ${i}`,
    colorName: 'Red',
    colorRgb: 'C91A09',
    quantity: 1,
    isSpare: false,
    imageUrl: null,
  }));
}

describe('SetCatalogView', () => {
  let fixture: ComponentFixture<SetCatalogView>;
  let element: HTMLElement;

  beforeEach(() => {
    registerLocaleData(localeIt);
    TestBed.configureTestingModule({ providers: [{ provide: LOCALE_ID, useValue: 'it' }] });
    fixture = TestBed.createComponent(SetCatalogView);
    element = fixture.nativeElement;
  });

  const render = async (overrides: Parameters<typeof catalogSet>[0] = {}) => {
    fixture.componentRef.setInput('set', catalogSet(overrides));
    await fixture.whenStable();
  };

  const mainImage = () => element.querySelector<HTMLImageElement>('.main-image img');
  const thumbnails = () => Array.from(element.querySelectorAll<HTMLButtonElement>('.thumbnails button'));

  it('mostra nome, numero, anno, pezzi formattati e disponibilità', async () => {
    await render();

    const name = element.querySelector('.set-name')!;
    expect(name.textContent).toContain('Millennium Falcon');
    expect(name.getAttribute('role')).toBe('heading');
    expect(name.getAttribute('aria-level')).toBe('2');
    expect(element.querySelector('dl')?.textContent).toContain('75192-1');
    expect(element.querySelector('dl')?.textContent).toContain('2017');
    expect(element.querySelector('dl')?.textContent).toContain('7.541');
    expect(element.querySelector('.badge')?.textContent).toBe('Disponibile');
  });

  it('usa il livello di titolo richiesto', async () => {
    fixture.componentRef.setInput('headingLevel', 3);
    await render();

    expect(element.querySelector('.set-name')?.getAttribute('aria-level')).toBe('3');
  });

  it('anno mancante: "Non noto"', async () => {
    await render({ year: null });

    expect(element.querySelector('dl')?.textContent).toContain('Non noto');
  });

  it('galleria: la miniatura scelta diventa l\'immagine principale', async () => {
    await render();

    expect(mainImage()?.getAttribute('src')).toBe('https://cdn.example.com/75192.jpg');
    expect(mainImage()?.alt).toBe('Millennium Falcon, foto 1 di 2');
    expect(thumbnails()[0].getAttribute('aria-pressed')).toBe('true');

    thumbnails()[1].click();
    await fixture.whenStable();

    expect(mainImage()?.getAttribute('src')).toBe('https://cdn.example.com/75192-b.jpg');
    expect(mainImage()?.alt).toBe('Millennium Falcon, foto 2 di 2');
    expect(thumbnails()[1].getAttribute('aria-pressed')).toBe('true');
    expect(thumbnails()[1].getAttribute('aria-label')).toBe('Mostra foto 2 di 2');
  });

  it('cambiando set torna alla prima foto', async () => {
    await render();
    thumbnails()[1].click();
    await fixture.whenStable();

    await render({ setNumber: '10294-1', images: ['https://cdn.example.com/a.jpg', 'https://cdn.example.com/b.jpg'] });

    expect(mainImage()?.getAttribute('src')).toBe('https://cdn.example.com/a.jpg');
  });

  it('una sola foto: niente miniature, alt senza contatore', async () => {
    await render({ images: ['https://cdn.example.com/75192.jpg'] });

    expect(thumbnails().length).toBe(0);
    expect(mainImage()?.alt).toBe('Millennium Falcon');
  });

  it('senza elenco foto usa l\'immagine principale', async () => {
    await render({ images: [] });

    expect(mainImage()?.getAttribute('src')).toBe('https://cdn.example.com/75192.jpg');
  });

  it('nessuna immagine: segnaposto con il nome del set', async () => {
    await render({ images: [], imageUrl: null });

    expect(mainImage()).toBeNull();
    expect(element.querySelector('.main-image [role="img"]')?.getAttribute('aria-label')).toBe('Millennium Falcon');
  });

  it('inventario: tipi, ricambi, colore e codice del pezzo', async () => {
    await render();

    expect(element.querySelector('summary')?.textContent).toContain('2 tipi');
    expect(element.querySelector('summary')?.textContent).toContain('più 2 pezzi di ricambio');
    const rows = element.querySelectorAll('.parts-table tbody tr');
    expect(rows.length).toBe(2);
    expect(rows[0].textContent).toContain('3001');
    expect(rows[0].querySelector<HTMLElement>('.swatch')?.style.backgroundColor).toBe('rgb(201, 26, 9)');
    expect(rows[1].querySelector('.spare')?.textContent).toBe('ricambio');
  });

  it('un solo pezzo di ricambio: dicitura al singolare', async () => {
    await render({ parts: [{ ...catalogSet().parts[1], quantity: 1 }] });

    expect(element.querySelector('summary')?.textContent).toContain('più 1 pezzo di ricambio');
  });

  it('nessun ricambio: niente dicitura', async () => {
    await render({ parts: parts(3) });

    expect(element.querySelector('summary')?.textContent).not.toContain('ricambio');
  });

  it('inventario lungo: mostra le prime righe e poi tutte su richiesta', async () => {
    await render({ parts: parts(INITIAL_PARTS_ROWS + 5) });

    expect(element.querySelectorAll('.parts-table tbody tr').length).toBe(INITIAL_PARTS_ROWS);
    const showAll = element.querySelector<HTMLButtonElement>('.show-all')!;
    expect(showAll.textContent).toContain(`Mostra tutti i ${INITIAL_PARTS_ROWS + 5} tipi di pezzi`);

    showAll.click();
    await fixture.whenStable();

    expect(element.querySelectorAll('.parts-table tbody tr').length).toBe(INITIAL_PARTS_ROWS + 5);
    expect(element.querySelector('.show-all')).toBeNull();
  });

  it('inventario corto: nessun pulsante "Mostra tutti"', async () => {
    await render({ parts: parts(INITIAL_PARTS_ROWS) });

    expect(element.querySelector('.show-all')).toBeNull();
  });

  it('inventario assente: messaggio dedicato', async () => {
    await render({ parts: [] });

    expect(element.querySelector('table')).toBeNull();
    expect(element.querySelector('.parts')?.textContent).toContain('non è disponibile');
  });
});
