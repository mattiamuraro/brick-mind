import { HttpErrorResponse } from '@angular/common/http';

/** RFC 7807 ProblemDetails restituito dall'API. */
export interface ProblemDetails {
  title?: string;
  detail?: string;
  status?: number;
  code?: string;
  errors?: Record<string, string[]>;
}

const FALLBACK_MESSAGE = 'Si è verificato un errore imprevisto. Riprova.';

/** Estrae un messaggio leggibile da un errore HTTP dell'API. */
export function toErrorMessage(error: unknown): string {
  if (!(error instanceof HttpErrorResponse)) {
    return FALLBACK_MESSAGE;
  }

  if (error.status === 0) {
    return 'Impossibile contattare il server. Verifica la connessione.';
  }

  const problem = error.error as ProblemDetails | null;
  const validationMessages = Object.values(problem?.errors ?? {}).flat();

  if (validationMessages.length > 0) {
    return validationMessages.join(' ');
  }

  return problem?.detail ?? problem?.title ?? FALLBACK_MESSAGE;
}
