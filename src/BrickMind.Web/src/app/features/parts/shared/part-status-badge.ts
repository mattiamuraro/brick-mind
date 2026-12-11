import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

import { PartStatus } from '../parts.models';

const LABELS: Record<PartStatus, string> = {
  inProduction: 'In produzione',
  retired: 'Fuori produzione',
  unknown: 'Mai in un set',
};

const CLASSES: Record<PartStatus, string> = {
  inProduction: 'badge-available',
  retired: 'badge-retired',
  unknown: 'badge-unknown',
};

/** Stato di produzione del pezzo: testo sempre presente, il colore è solo un rinforzo. */
@Component({
  selector: 'bm-part-status-badge',
  template: `<span [class]="'badge ' + cssClass()">{{ label() }}</span>`,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PartStatusBadge {
  readonly status = input.required<PartStatus>();

  protected readonly label = computed(() => LABELS[this.status()]);
  protected readonly cssClass = computed(() => CLASSES[this.status()]);
}
