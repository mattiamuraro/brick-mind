import { registerLocaleData } from '@angular/common';
import localeIt from '@angular/common/locales/it';
import { LOCALE_ID } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';

import { PartStats } from '../dashboard.models';
import { PartStatsWidgets } from './part-stats';

const STATS: PartStats = {
  total: 12345,
  top: [
    {
      partNumber: '3001',
      name: 'Brick 2 x 4',
      colorName: 'Red',
      colorRgb: 'C91A09',
      imageUrl: null,
      quantity: 450,
    },
    {
      partNumber: '3020',
      name: 'Plate 2 x 4',
      colorName: 'Black',
      colorRgb: null,
      imageUrl: null,
      quantity: 120,
    },
  ],
  estimatedWeightGrams: 2345.6,
  estimatedStackHeightMeters: 42.5,
  estimatedValueEur: 1234.5,
};

describe('PartStatsWidgets', () => {
  let fixture: ComponentFixture<PartStatsWidgets>;
  let element: HTMLElement;

  beforeEach(async () => {
    registerLocaleData(localeIt);
    await TestBed.configureTestingModule({
      imports: [PartStatsWidgets],
      providers: [provideRouter([]), { provide: LOCALE_ID, useValue: 'it' }],
    }).compileComponents();

    fixture = TestBed.createComponent(PartStatsWidgets);
    element = fixture.nativeElement;
  });

  function render(stats: PartStats): void {
    fixture.componentRef.setInput('stats', stats);
    fixture.detectChanges();
  }

  function valueOf(id: string): string {
    return (
      element
        .querySelector(`[aria-labelledby="${id}"] .value`)
        ?.textContent?.replace(/\s+/g, ' ')
        .trim() ?? ''
    );
  }

  it('mostra totale, peso in kg e altezza in metri', () => {
    render(STATS);

    expect(valueOf('stat-total')).toBe('12.345');
    expect(valueOf('stat-weight')).toBe('2,3 kg');
    expect(valueOf('stat-height')).toBe('42,50 m');
  });

  it('mostra il valore dei pezzi in euro', () => {
    render(STATS);

    expect(valueOf('stat-value')).toBe('1.234,50 €');
  });

  it('mostra il peso in grammi sotto il chilo', () => {
    render({ ...STATS, estimatedWeightGrams: 456.7 });

    expect(valueOf('stat-weight')).toBe('457 g');
  });

  it('elenca i pezzi più presenti in ordine', () => {
    render(STATS);

    const items = Array.from(element.querySelectorAll('.top-parts li'));
    expect(items).toHaveLength(2);
    expect(items[0].textContent).toContain('Brick 2 x 4');
    expect(items[0].textContent).toContain('Red');
    expect(items[0].textContent).toContain('450');
    expect(items[1].textContent).toContain('Plate 2 x 4');
  });

  it('senza pezzi invita a registrare un set', () => {
    render({
      total: 0,
      top: [],
      estimatedWeightGrams: 0,
      estimatedStackHeightMeters: 0,
      estimatedValueEur: 0,
    });

    expect(element.querySelector('.top-parts ol')).toBeNull();
    expect(element.querySelector<HTMLAnchorElement>('.top-parts a')?.getAttribute('href')).toBe(
      '/sets/new',
    );
  });
});
