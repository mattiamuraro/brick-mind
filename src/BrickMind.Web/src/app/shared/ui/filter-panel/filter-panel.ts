import { ChangeDetectionStrategy, Component, input, signal } from '@angular/core';

let nextId = 0;

/**
 * Contenitore dei filtri delle pagine elenco. Sugli schermi larghi i filtri sono sempre visibili; sui
 * telefoni sono raccolti dietro un pulsante, così i risultati non finiscono sotto la piega.
 */
@Component({
  selector: 'bm-filter-panel',
  template: `
    <button
      type="button"
      class="btn btn-secondary filter-toggle"
      [attr.aria-expanded]="open()"
      [attr.aria-controls]="bodyId"
      (click)="open.set(!open())"
    >
      <svg viewBox="0 0 24 24" aria-hidden="true" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round">
        <path d="M4 6h16M7 12h10M10 18h4" />
      </svg>
      {{ open() ? 'Nascondi filtri' : 'Filtri e ordinamento' }}
      @if (active()) {
        <span class="active-dot" aria-hidden="true"></span>
        <span class="visually-hidden">(filtri attivi)</span>
      }
    </button>
    <div class="filter-body" [id]="bodyId" [class.open]="open()">
      <ng-content />
    </div>
  `,
  styleUrl: './filter-panel.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FilterPanel {
  /** Ci sono filtri attivi: lo segnala sul pulsante quando il pannello è chiuso. */
  readonly active = input(false);

  protected readonly open = signal(false);
  protected readonly bodyId = `filter-panel-${nextId++}`;
}
