import { ChangeDetectionStrategy, Component, model } from '@angular/core';

export type ViewMode = 'list' | 'grid';

/** Scelta tra elenco (tabella) e griglia di schede nelle pagine elenco. */
@Component({
  selector: 'bm-view-toggle',
  template: `
    <div class="view-toggle" role="group" aria-label="Modalità di visualizzazione">
      <button type="button" [attr.aria-pressed]="mode() === 'list'" (click)="mode.set('list')">
        <span class="icon icon-list" aria-hidden="true"></span>Elenco
      </button>
      <button type="button" [attr.aria-pressed]="mode() === 'grid'" (click)="mode.set('grid')">
        <span class="icon icon-grid" aria-hidden="true"></span>Griglia
      </button>
    </div>
  `,
  styleUrl: './view-toggle.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ViewToggle {
  readonly mode = model.required<ViewMode>();
}
