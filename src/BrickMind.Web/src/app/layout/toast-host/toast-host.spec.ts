import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';

import { Toasts } from '../../core/notifications/toasts';
import { ToastHost } from './toast-host';

describe('ToastHost', () => {
  it('mostra gli avvisi in una regione annunciata, con collegamento e chiusura', async () => {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    const toasts = TestBed.inject(Toasts);
    const fixture = TestBed.createComponent(ToastHost);
    const element: HTMLElement = fixture.nativeElement;

    toasts.show({ tone: 'success', message: 'Il progetto è pronto.', link: { label: 'Apri il progetto', commands: ['/playground', 'p1'] } });
    await fixture.whenStable();

    expect(element.querySelector('[aria-live="polite"]')?.textContent).toContain('Il progetto è pronto.');
    expect(element.querySelector('a')?.getAttribute('href')).toBe('/playground/p1');

    element.querySelector('button')!.click();
    await fixture.whenStable();

    expect(element.querySelector('.toast')).toBeNull();
  });
});
