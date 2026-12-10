import { DOCUMENT } from '@angular/common';
import { effect, inject, signal, WritableSignal } from '@angular/core';

/**
 * Signal ricordato nel localStorage: parte dal valore salvato (se è tra quelli ammessi) e salva ogni modifica.
 * Lo storage può mancare o essere bloccato (modalità privata, quota): in quel caso il valore vive solo in memoria.
 * Va creato in un contesto di injection.
 */
export function storedSignal<T extends string>(key: string, allowed: readonly T[], fallback: T): WritableSignal<T> {
  const storage = inject(DOCUMENT).defaultView?.localStorage;
  const state = signal<T>(read(storage, key, allowed) ?? fallback);

  effect(() => {
    const value = state();
    try {
      storage?.setItem(key, value);
    } catch {
      // Storage non disponibile: il valore resta in memoria.
    }
  });

  return state;
}

function read<T extends string>(storage: Storage | undefined, key: string, allowed: readonly T[]): T | null {
  try {
    const value = storage?.getItem(key);
    return allowed.find((item) => item === value) ?? null;
  } catch {
    return null;
  }
}
