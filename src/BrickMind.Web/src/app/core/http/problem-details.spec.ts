import { HttpErrorResponse } from '@angular/common/http';

import { toErrorMessage } from './problem-details';

describe('toErrorMessage', () => {
  it('usa un messaggio generico per errori non HTTP', () => {
    expect(toErrorMessage(new Error('boom'))).toBe('Si è verificato un errore imprevisto. Riprova.');
  });

  it('segnala server non raggiungibile per status 0', () => {
    expect(toErrorMessage(new HttpErrorResponse({ status: 0 }))).toContain('Impossibile contattare il server');
  });

  it('unisce gli errori di validazione per campo', () => {
    const error = new HttpErrorResponse({
      status: 400,
      error: { title: 'Richiesta non valida', errors: { Email: ['Email non valida.'], Password: ['Troppo corta.'] } },
    });

    expect(toErrorMessage(error)).toBe('Email non valida. Troppo corta.');
  });

  it('preferisce detail a title', () => {
    const error = new HttpErrorResponse({
      status: 401,
      error: { title: 'Non autenticato', detail: 'Email o password non validi.' },
    });

    expect(toErrorMessage(error)).toBe('Email o password non validi.');
  });

  it('usa title se detail manca', () => {
    const error = new HttpErrorResponse({ status: 409, error: { title: 'Conflitto' } });

    expect(toErrorMessage(error)).toBe('Conflitto');
  });

  it('usa il messaggio generico se il corpo non è ProblemDetails', () => {
    const error = new HttpErrorResponse({ status: 500, error: null });

    expect(toErrorMessage(error)).toBe('Si è verificato un errore imprevisto. Riprova.');
  });
});
