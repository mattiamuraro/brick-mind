import { DOCUMENT } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter } from 'rxjs';

import { AuthService } from '../../core/auth/auth.service';
import { Toasts } from '../../core/notifications/toasts';
import { PlaygroundJobs } from '../../features/playground/playground-jobs';
import { ThemeToggle } from '../../shared/ui/theme-toggle/theme-toggle';
import { ToastHost } from '../toast-host/toast-host';

/**
 * Layout dell'area autenticata: intestazione con navigazione, tema, utente e logout, avvisi dell'app. Sui
 * telefoni la navigazione è in un menu a comparsa. Finché l'utente è nell'area autenticata segue i lavori
 * del portale in background, per avvisarlo quando terminano.
 */
@Component({
  selector: 'bm-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, ToastHost, ThemeToggle],
  templateUrl: './shell.html',
  styleUrl: './shell.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    '(document:keydown.escape)': 'closeMenu(true)',
  },
})
export class Shell {
  private readonly router = inject(Router);
  private readonly document = inject(DOCUMENT);
  protected readonly auth = inject(AuthService);
  protected readonly loggingOut = signal(false);
  protected readonly jobs = inject(PlaygroundJobs);

  /** Menu di navigazione aperto (solo sugli schermi stretti; su quelli larghi è sempre visibile). */
  protected readonly menuOpen = signal(false);

  constructor() {
    const toasts = inject(Toasts);
    this.jobs.start();
    inject(DestroyRef).onDestroy(() => {
      this.jobs.stop();
      toasts.clear();
    });

    this.router.events
      .pipe(
        filter((event) => event instanceof NavigationEnd),
        takeUntilDestroyed(),
      )
      .subscribe(() => this.menuOpen.set(false));
  }

  protected toggleMenu(): void {
    this.menuOpen.update((open) => !open);
  }

  /** Chiude il menu; con Esc riporta il focus sul pulsante che lo apre. */
  protected closeMenu(restoreFocus = false): void {
    if (!this.menuOpen()) return;
    this.menuOpen.set(false);
    if (restoreFocus) this.document.getElementById('menu-button')?.focus();
  }

  protected async logout(): Promise<void> {
    this.loggingOut.set(true);
    try {
      await this.auth.logout();
    } catch {
      // La sessione locale è comunque azzerata dal servizio.
    } finally {
      this.loggingOut.set(false);
      await this.router.navigate(['/login']);
    }
  }
}
