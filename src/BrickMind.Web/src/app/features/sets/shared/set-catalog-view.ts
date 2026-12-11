import { DatePipe, DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, input, linkedSignal } from '@angular/core';

import { CatalogSet } from '../sets.models';
import { AvailabilityBadge } from './availability-badge';
import { SetImage } from '../../../shared/ui/set-image/set-image';

/** Righe dell'inventario mostrate prima di "Mostra tutti". */
export const INITIAL_PARTS_ROWS = 50;

/** Dati del set recuperati dal catalogo: galleria foto, caratteristiche e inventario dei pezzi. */
@Component({
  selector: 'bm-set-catalog-view',
  imports: [DatePipe, DecimalPipe, AvailabilityBadge, SetImage],
  templateUrl: './set-catalog-view.html',
  styleUrl: './set-catalog-view.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SetCatalogView {
  readonly set = input.required<CatalogSet>();
  readonly headingLevel = input<2 | 3>(2);

  protected readonly images = computed(() => {
    const set = this.set();
    return set.images.length > 0 ? set.images : set.imageUrl ? [set.imageUrl] : [];
  });

  protected readonly selectedImage = linkedSignal({ source: this.images, computation: () => 0 });

  protected readonly currentImage = computed(() => this.images().at(this.selectedImage()) ?? null);

  protected readonly showAllParts = linkedSignal({ source: this.set, computation: () => false });

  protected readonly visibleParts = computed(() => {
    const parts = this.set().parts;
    return this.showAllParts() ? parts : parts.slice(0, INITIAL_PARTS_ROWS);
  });

  protected readonly spareCount = computed(() =>
    this.set()
      .parts.filter((p) => p.isSpare)
      .reduce((sum, p) => sum + p.quantity, 0),
  );
}
