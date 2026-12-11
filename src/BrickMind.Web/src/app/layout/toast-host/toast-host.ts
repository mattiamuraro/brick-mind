import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';

import { Toasts } from '../../core/notifications/toasts';

/** Avvisi dell'app (es. "il progetto è pronto"), annunciati anche dai lettori di schermo. */
@Component({
  selector: 'bm-toast-host',
  imports: [RouterLink],
  template: `
    <section class="toasts" aria-label="Avvisi" aria-live="polite" aria-relevant="additions">
      @for (toast of toasts.toasts(); track toast.id) {
        <div
          [class]="'toast toast-' + toast.tone"
          (mouseenter)="toasts.pause(toast.id)"
          (mouseleave)="toasts.resume(toast.id)"
          (focusin)="toasts.pause(toast.id)"
          (focusout)="toasts.resume(toast.id)"
        >
          <p class="toast-message">{{ toast.message }}</p>
          <div class="toast-actions">
            @if (toast.link; as link) {
              <a [routerLink]="link.commands" class="toast-link" (click)="toasts.dismiss(toast.id)">{{ link.label }}</a>
            }
            <button type="button" class="toast-close" (click)="toasts.dismiss(toast.id)">
              Chiudi<span class="visually-hidden"> l'avviso</span>
            </button>
          </div>
        </div>
      }
    </section>
  `,
  styles: `
    .toasts {
      position: fixed;
      right: max(1rem, env(safe-area-inset-right));
      bottom: max(1rem, env(safe-area-inset-bottom));
      z-index: 100;
      display: flex;
      flex-direction: column;
      gap: 0.5rem;
      width: min(24rem, calc(100vw - 2rem));
      pointer-events: none;
    }

    .toast {
      padding: 0.875rem 1rem;
      color: var(--bm-text);
      background: var(--bm-surface);
      border: 1px solid var(--bm-border);
      border-left-width: 4px;
      border-radius: var(--bm-radius);
      box-shadow: var(--bm-shadow-strong);
      pointer-events: auto;
    }

    .toast-success {
      border-left-color: var(--bm-success-text);
    }

    .toast-error {
      border-left-color: var(--bm-danger-text);
    }

    .toast-message {
      margin: 0 0 0.5rem;
    }

    .toast-actions {
      display: flex;
      gap: 1rem;
      align-items: center;
      justify-content: flex-end;
    }

    .toast-link {
      font-weight: 600;
    }

    .toast-close {
      padding: 0.25rem 0.5rem;
      color: var(--bm-text-muted);
      font: inherit;
      background: none;
      border: 1px solid var(--bm-border);
      border-radius: var(--bm-radius-sm);
      cursor: pointer;
      min-height: 2.25rem;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ToastHost {
  protected readonly toasts = inject(Toasts);
}
