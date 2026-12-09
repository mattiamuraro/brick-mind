import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';

import { AuthService } from '../../core/auth/auth.service';
import { Toasts } from '../../core/notifications/toasts';
import { PlaygroundJobs } from '../../features/playground/playground-jobs';
import { ToastHost } from '../toast-host/toast-host';

/**
 * Layout dell'area autenticata: intestazione con utente e logout, avvisi dell'app. Finché l'utente è
 * nell'area autenticata segue i lavori del portale in background, per avvisarlo quando terminano.
 */
@Component({
  selector: 'bm-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, ToastHost],
  templateUrl: './shell.html',
  styleUrl: './shell.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Shell {
  private readonly router = inject(Router);
  protected readonly auth = inject(AuthService);
  protected readonly loggingOut = signal(false);
  protected readonly jobs = inject(PlaygroundJobs);

  constructor() {
    const toasts = inject(Toasts);
    this.jobs.start();
    inject(DestroyRef).onDestroy(() => {
      this.jobs.stop();
      toasts.clear();
    });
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
