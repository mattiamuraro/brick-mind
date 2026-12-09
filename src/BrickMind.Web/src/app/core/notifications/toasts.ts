import { Injectable, signal } from '@angular/core';

export type ToastTone = 'success' | 'error';

export interface Toast {
  id: number;
  tone: ToastTone;
  message: string;
  /** Collegamento proposto con l'avviso (es. il progetto pronto). */
  link?: { label: string; commands: unknown[] };
}

/**
 * Avvisi mostrati sopra qualunque pagina (vedi `bm-toast-host`). Le conferme spariscono da sole dopo
 * {@link TOAST_DURATION_MS} (il tempo si ferma mentre l'utente le punta o vi porta il focus);
 * gli errori restano finché l'utente non li chiude.
 */
export const MAX_TOASTS = 4;
export const TOAST_DURATION_MS = 8000;

@Injectable({ providedIn: 'root' })
export class Toasts {
  private nextId = 1;
  private readonly items = signal<readonly Toast[]>([]);
  private readonly timers = new Map<number, ReturnType<typeof setTimeout>>();

  readonly toasts = this.items.asReadonly();

  show(toast: Omit<Toast, 'id'>): number {
    const id = this.nextId++;
    this.items.update((items) => [...items, { ...toast, id }].slice(-MAX_TOASTS));
    this.resume(id);
    return id;
  }

  dismiss(id: number): void {
    this.pause(id);
    this.items.update((items) => items.filter((t) => t.id !== id));
  }

  /** L'utente sta leggendo l'avviso: non deve sparire. */
  pause(id: number): void {
    clearTimeout(this.timers.get(id));
    this.timers.delete(id);
  }

  /** Riavvia il conto alla rovescia delle conferme (gli errori restano). */
  resume(id: number): void {
    const toast = this.items().find((t) => t.id === id);
    if (toast?.tone !== 'success' || this.timers.has(id)) return;
    this.timers.set(id, setTimeout(() => this.dismiss(id), TOAST_DURATION_MS));
  }

  clear(): void {
    for (const timer of this.timers.values()) clearTimeout(timer);
    this.timers.clear();
    this.items.set([]);
  }
}
