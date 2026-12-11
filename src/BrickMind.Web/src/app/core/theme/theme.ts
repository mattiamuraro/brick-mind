import { DOCUMENT } from '@angular/common';
import { computed, DestroyRef, effect, inject, Injectable, signal } from '@angular/core';

import { storedSignal } from '../storage/stored-signal';

export type ThemePreference = 'system' | 'light' | 'dark';
export type ResolvedTheme = 'light' | 'dark';

/** Chiave del localStorage: letta anche dallo script inline di index.html, che applica il tema prima dell'avvio. */
export const THEME_STORAGE_KEY = 'bm.theme';

/** Colore della barra del browser sui telefoni, uguale allo sfondo della barra in alto dell'app. */
const THEME_COLORS: Record<ResolvedTheme, string> = { light: '#ffffff', dark: '#1e1e1e' };

/**
 * Tema chiaro/scuro. Finché l'utente non sceglie segue il sistema operativo; la scelta esplicita è salvata
 * nel localStorage e riproposta alle visite successive. Il tema è applicato come attributo data-theme su
 * <html> (vedi src/styles/_tokens.scss).
 */
@Injectable({ providedIn: 'root' })
export class Theme {
  private readonly document = inject(DOCUMENT);

  readonly preference = storedSignal<ThemePreference>(THEME_STORAGE_KEY, ['system', 'light', 'dark'], 'system');

  private readonly systemDark = signal(false);

  readonly resolved = computed<ResolvedTheme>(() => {
    const preference = this.preference();
    if (preference !== 'system') return preference;
    return this.systemDark() ? 'dark' : 'light';
  });

  constructor() {
    const media = this.document.defaultView?.matchMedia?.('(prefers-color-scheme: dark)');
    if (media) {
      this.systemDark.set(media.matches);
      const listener = (event: MediaQueryListEvent) => this.systemDark.set(event.matches);
      media.addEventListener('change', listener);
      inject(DestroyRef).onDestroy(() => media.removeEventListener('change', listener));
    }

    effect(() => this.apply(this.preference(), this.resolved()));
  }

  /** Passa al tema opposto a quello visualizzato e ricorda la scelta. */
  toggle(): void {
    this.preference.set(this.resolved() === 'dark' ? 'light' : 'dark');
  }

  private apply(preference: ThemePreference, resolved: ResolvedTheme): void {
    const root = this.document.documentElement;

    // Niente transizioni durante il cambio: evita che ogni elemento animi il proprio colore.
    root.classList.add('theme-switching');
    if (preference === 'system') {
      delete root.dataset['theme'];
    } else {
      root.dataset['theme'] = preference;
    }
    this.document.defaultView?.requestAnimationFrame?.(() => root.classList.remove('theme-switching'));

    // index.html ne dichiara una per tema di sistema (media query): da qui in poi ne basta una, sempre allineata.
    const [meta = this.document.createElement('meta'), ...others] = Array.from(
      this.document.querySelectorAll<HTMLMetaElement>('meta[name="theme-color"]'),
    );
    others.forEach((extra) => extra.remove());
    meta.name = 'theme-color';
    meta.removeAttribute('media');
    meta.content = THEME_COLORS[resolved];
    if (!meta.isConnected) this.document.head.appendChild(meta);
  }
}
