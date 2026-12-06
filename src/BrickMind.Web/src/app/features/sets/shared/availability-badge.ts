import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/** Stato di commercializzazione del set: testo sempre presente, il colore è solo un rinforzo. */
@Component({
  selector: 'bm-availability-badge',
  template: `<span [class]="'badge badge-' + state()">{{ label() }}</span>`,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AvailabilityBadge {
  readonly available = input.required<boolean | null>();

  protected readonly state = computed(() => {
    const available = this.available();
    return available === null ? 'unknown' : available ? 'available' : 'retired';
  });

  protected readonly label = computed(() => {
    switch (this.state()) {
      case 'available':
        return 'Disponibile';
      case 'retired':
        return 'Fuori produzione';
      default:
        return 'Disponibilità non nota';
    }
  });
}
