import { DOCUMENT } from '@angular/common';
import { Injectable, computed, inject, signal } from '@angular/core';

export type NotificationPermissionState = NotificationPermission | 'unsupported';

/**
 * Notifiche del sistema operativo (API Notification del browser), usate quando la scheda dell'app
 * non è in primo piano. Restano locali: nessun servizio push esterno.
 */
@Injectable({ providedIn: 'root' })
export class BrowserNotifications {
  private readonly document = inject(DOCUMENT);
  private readonly api = (this.document.defaultView as (Window & { Notification?: typeof Notification }) | null)
    ?.Notification;

  private readonly state = signal<NotificationPermissionState>(this.api ? this.api.permission : 'unsupported');

  readonly permission = this.state.asReadonly();
  /** Si può ancora chiedere il permesso (mai concesso né negato). */
  readonly canAsk = computed(() => this.state() === 'default');
  readonly enabled = computed(() => this.state() === 'granted');

  /** Va chiamata in risposta a un gesto dell'utente (click), come richiedono i browser. */
  async requestPermission(): Promise<boolean> {
    if (!this.api) return false;
    try {
      this.state.set(await this.api.requestPermission());
    } catch {
      this.state.set(this.api.permission);
    }
    return this.enabled();
  }

  /** La pagina non è visibile: l'utente non vedrebbe un avviso dentro l'app. */
  isPageHidden(): boolean {
    return this.document.visibilityState === 'hidden';
  }

  show(title: string, body: string, onClick?: () => void): void {
    if (!this.api || !this.enabled()) return;
    try {
      const notification = new this.api(title, { body, icon: '/favicon.ico', lang: 'it' });
      notification.onclick = () => {
        this.document.defaultView?.focus();
        onClick?.();
        notification.close();
      };
    } catch {
      // Alcuni browser (es. Chrome su Android) permettono le notifiche solo dal service worker.
    }
  }
}
