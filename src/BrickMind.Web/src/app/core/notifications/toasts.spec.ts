import { TestBed } from '@angular/core/testing';

import { MAX_TOASTS, TOAST_DURATION_MS, Toasts } from './toasts';

describe('Toasts', () => {
  let toasts: Toasts;

  beforeEach(() => (toasts = TestBed.inject(Toasts)));

  it('aggiunge e chiude gli avvisi', () => {
    const first = toasts.show({ tone: 'success', message: 'Pronto' });
    toasts.show({ tone: 'error', message: 'Errore' });

    toasts.dismiss(first);

    expect(toasts.toasts().map((t) => t.message)).toEqual(['Errore']);
  });

  it('tiene solo gli avvisi più recenti', () => {
    for (let i = 0; i < MAX_TOASTS + 2; i++) toasts.show({ tone: 'success', message: `n${i}` });

    expect(toasts.toasts()).toHaveLength(MAX_TOASTS);
    expect(toasts.toasts()[0].message).toBe('n2');
  });

  it("le conferme spariscono da sole, ma non mentre l'utente le legge; gli errori restano", () => {
    vi.useFakeTimers();
    try {
      const done = toasts.show({ tone: 'success', message: 'Pronto' });
      const read = toasts.show({ tone: 'success', message: 'In lettura' });
      toasts.show({ tone: 'error', message: 'Errore' });
      toasts.pause(read);

      vi.advanceTimersByTime(TOAST_DURATION_MS);
      expect(toasts.toasts().map((t) => t.message)).toEqual(['In lettura', 'Errore']);

      toasts.resume(read);
      vi.advanceTimersByTime(TOAST_DURATION_MS);
      expect(toasts.toasts().map((t) => t.message)).toEqual(['Errore']);
      expect(done).toBeGreaterThan(0);
    } finally {
      vi.useRealTimers();
    }
  });
});
