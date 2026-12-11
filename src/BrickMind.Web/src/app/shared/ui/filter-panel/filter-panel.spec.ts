import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';

import { FilterPanel } from './filter-panel';

@Component({
  imports: [FilterPanel],
  template: '<bm-filter-panel [active]="true"><form class="filters"></form></bm-filter-panel>',
})
class Host {}

describe('FilterPanel', () => {
  it('proietta i filtri e li apre e chiude dal pulsante', async () => {
    const fixture = TestBed.createComponent(Host);
    await fixture.whenStable();
    const element: HTMLElement = fixture.nativeElement;
    const button = element.querySelector('button')!;
    const body = element.querySelector('.filter-body')!;

    expect(body.querySelector('form.filters')).not.toBeNull();
    expect(button.getAttribute('aria-controls')).toBe(body.id);
    expect(button.getAttribute('aria-expanded')).toBe('false');
    expect(button.textContent).toContain('filtri attivi');

    button.click();
    await fixture.whenStable();

    expect(button.getAttribute('aria-expanded')).toBe('true');
    expect(body.classList).toContain('open');
  });
});
