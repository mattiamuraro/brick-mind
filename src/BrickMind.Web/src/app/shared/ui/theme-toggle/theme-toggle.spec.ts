import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';

import { ResolvedTheme, Theme } from '../../../core/theme/theme';
import { ThemeToggle } from './theme-toggle';

describe('ThemeToggle', () => {
  it('descrive il tema che attiva e lo cambia al clic', async () => {
    const resolved = signal<ResolvedTheme>('light');
    const toggle = vi.fn(() => resolved.update((t) => (t === 'dark' ? 'light' : 'dark')));
    TestBed.configureTestingModule({ providers: [{ provide: Theme, useValue: { resolved, toggle } }] });

    const fixture = TestBed.createComponent(ThemeToggle);
    await fixture.whenStable();
    const button: HTMLButtonElement = fixture.nativeElement.querySelector('button');

    expect(button.getAttribute('aria-label')).toBe('Passa al tema scuro');

    button.click();
    await fixture.whenStable();

    expect(toggle).toHaveBeenCalledOnce();
    expect(button.getAttribute('aria-label')).toBe('Passa al tema chiaro');
  });
});
