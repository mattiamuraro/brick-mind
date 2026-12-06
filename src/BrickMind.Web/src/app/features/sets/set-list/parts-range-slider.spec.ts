import { ComponentFixture, TestBed } from '@angular/core/testing';

import { PartsRangeSelection, PartsRangeSlider } from './parts-range-slider';

describe('PartsRangeSlider', () => {
  let fixture: ComponentFixture<PartsRangeSlider>;
  let emitted: PartsRangeSelection[];

  beforeEach(async () => {
    fixture = TestBed.createComponent(PartsRangeSlider);
    fixture.componentRef.setInput('floor', 100);
    fixture.componentRef.setInput('ceil', 1000);
    emitted = [];
    fixture.componentInstance.valueChange.subscribe((v) => emitted.push(v));
    await fixture.whenStable();
  });

  const inputs = () => fixture.nativeElement.querySelectorAll('input') as NodeListOf<HTMLInputElement>;

  const move = (input: HTMLInputElement, value: number) => {
    input.value = String(value);
    input.dispatchEvent(new Event('input'));
  };

  it('ha due cursori etichettati e mostra l\'intervallo completo', () => {
    const [low, high] = Array.from(inputs());

    expect(low.getAttribute('aria-label')).toBe('Numero minimo di pezzi');
    expect(high.getAttribute('aria-label')).toBe('Numero massimo di pezzi');
    expect(fixture.nativeElement.textContent).toContain('100 – 1000 pezzi');
  });

  it('emette i limiti scelti', () => {
    move(inputs()[0], 300);

    expect(emitted.at(-1)).toEqual({ min: 300, max: null });
  });

  it('un cursore a fine scala significa "nessun limite"', () => {
    fixture.componentRef.setInput('value', { min: null, max: 600 });
    fixture.detectChanges();

    move(inputs()[1], 1000);

    expect(emitted.at(-1)).toEqual({ min: null, max: null });
  });

  it('il minimo non può superare il massimo', () => {
    fixture.componentRef.setInput('value', { min: null, max: 400 });
    fixture.detectChanges();

    move(inputs()[0], 900);

    expect(emitted.at(-1)).toEqual({ min: 400, max: 400 });
  });
});
