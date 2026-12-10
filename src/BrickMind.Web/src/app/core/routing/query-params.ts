import { Params } from '@angular/router';

/** Testo di un parametro della query string ('' se assente o ripetuto). */
export function textParam(params: Params, key: string): string {
  const value = params[key];
  return typeof value === 'string' ? value : '';
}

/** Valore di un parametro se è tra quelli ammessi, altrimenti il default. */
export function oneOfParam<T extends string>(params: Params, key: string, allowed: readonly T[], fallback: T): T {
  const value = params[key];
  return allowed.find((item) => item === value) ?? fallback;
}

/** Intero di un parametro se valido e almeno `min`, altrimenti null. */
export function intParam(params: Params, key: string, min: number): number | null {
  const value = params[key];
  const parsed = typeof value === 'string' && value !== '' ? Number(value) : NaN;
  return Number.isInteger(parsed) && parsed >= min ? parsed : null;
}
