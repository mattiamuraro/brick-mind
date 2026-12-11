import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';

import { ViewMode, ViewToggle } from './view-toggle';

@Component({
  imports: [ViewToggle],
  template: '<bm-view-toggle [(mode)]="mode" />',
})
class Host {
  readonly mode = signal<ViewMode>('list');
}

describe('ViewToggle', () => {
  it('indica la modalità attiva e la cambia al clic', async () => {
    const fixture = TestBed.createComponent(Host);
    await fixture.whenStable();
    const [list, grid] = Array.from<HTMLButtonElement>(fixture.nativeElement.querySelectorAll('button'));

    expect(list.getAttribute('aria-pressed')).toBe('true');
    expect(grid.getAttribute('aria-pressed')).toBe('false');

    grid.click();
    await fixture.whenStable();

    expect(fixture.componentInstance.mode()).toBe('grid');
    expect(grid.getAttribute('aria-pressed')).toBe('true');
  });
});
