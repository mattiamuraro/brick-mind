import { CurrencyPipe, DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';

import { SetImage } from '../../../shared/ui/set-image/set-image';
import { PartStats } from '../dashboard.models';

/** Widget della home con le statistiche sui pezzi della collezione. */
@Component({
  selector: 'bm-part-stats',
  imports: [CurrencyPipe, DecimalPipe, RouterLink, SetImage],
  templateUrl: './part-stats.html',
  styleUrl: './part-stats.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PartStatsWidgets {
  readonly stats = input.required<PartStats>();

  /** Sotto il chilo il peso è mostrato in grammi, sopra in kg. */
  protected readonly weight = computed(() => {
    const grams = this.stats().estimatedWeightGrams;
    return grams < 1000
      ? { value: Math.round(grams), unit: 'g', format: '1.0-0' }
      : { value: grams / 1000, unit: 'kg', format: '1.1-1' };
  });
}
