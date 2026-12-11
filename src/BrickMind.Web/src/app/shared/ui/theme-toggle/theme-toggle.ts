import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';

import { Theme } from '../../../core/theme/theme';

/** Pulsante per passare dal tema chiaro a quello scuro e viceversa. */
@Component({
  selector: 'bm-theme-toggle',
  template: `
    <button
      type="button"
      class="btn btn-icon"
      [attr.aria-label]="label()"
      [attr.title]="label()"
      (click)="theme.toggle()"
    >
      @if (theme.resolved() === 'dark') {
        <!-- Sole: il tema che si attiva. -->
        <svg viewBox="0 0 24 24" aria-hidden="true" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round">
          <circle cx="12" cy="12" r="4.5" />
          <path d="M12 2v2M12 20v2M4.9 4.9l1.4 1.4M17.7 17.7l1.4 1.4M2 12h2M20 12h2M4.9 19.1l1.4-1.4M17.7 6.3l1.4-1.4" />
        </svg>
      } @else {
        <!-- Luna. -->
        <svg viewBox="0 0 24 24" aria-hidden="true" fill="none" stroke="currentColor" stroke-width="2" stroke-linejoin="round">
          <path d="M20.5 14.5A8.5 8.5 0 0 1 9.5 3.5a8.5 8.5 0 1 0 11 11Z" />
        </svg>
      }
    </button>
  `,
  styles: `
    :host {
      display: inline-flex;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ThemeToggle {
  protected readonly theme = inject(Theme);

  protected readonly label = computed(() =>
    this.theme.resolved() === 'dark' ? 'Passa al tema chiaro' : 'Passa al tema scuro',
  );
}
