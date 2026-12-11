import { DecimalPipe } from '@angular/common';
import { HttpErrorResponse, httpResource } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  input,
  linkedSignal,
  signal,
} from '@angular/core';
import { RouterLink } from '@angular/router';

import { toErrorMessage } from '../../../core/http/problem-details';
import { SetImage } from '../../sets/shared/set-image';
import { OfficialStoreAvailability, PartColor, PartDetails } from '../parts.models';
import { PartsService } from '../parts.service';
import { PartStatusBadge } from '../shared/part-status-badge';
import { PartMarket } from './part-market';

export const MAX_LOOSE_QUANTITY = 99_999;

const OFFICIAL_STORE_LABELS: Record<OfficialStoreAvailability, string> = {
  likely: 'Probabilmente disponibile',
  unlikely: 'Non più venduto',
  unknown: 'Non noto',
};

/**
 * Scheda di un pezzo (rotta /parts/:partNumber): dati del catalogo, peso e misure, colori con anni di
 * produzione e disponibilità (store ufficiali LEGO e venditori terzi), pezzi posseduti e sfusi modificabili.
 */
@Component({
  selector: 'bm-part-detail',
  imports: [DecimalPipe, RouterLink, SetImage, PartStatusBadge, PartMarket],
  templateUrl: './part-detail.html',
  styleUrl: './part-detail.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PartDetail {
  private readonly parts = inject(PartsService);

  /** Codice dalla rotta. */
  readonly partNumber = input.required<string>();

  protected readonly resource = httpResource<PartDetails>(
    () => `/api/parts/${encodeURIComponent(this.partNumber())}`,
  );

  /** Pezzo corrente: quello caricato, poi aggiornato localmente dopo il salvataggio dei pezzi sfusi. */
  protected readonly part = linkedSignal(() =>
    this.resource.hasValue() ? this.resource.value() : undefined,
  );

  protected readonly notFound = computed(() => {
    const error = this.resource.error();
    return error instanceof HttpErrorResponse && error.status === 404;
  });

  /** Colore di cui mostrare le offerte dei venditori terzi. */
  protected readonly marketColorId = linkedSignal<PartDetails | undefined, number | null>({
    source: () => this.part(),
    computation: (part, previous) =>
      previous && part?.partNumber === previous.source?.partNumber ? previous.value : null,
  });

  protected readonly marketColor = computed(() => {
    const id = this.marketColorId();
    return id === null ? null : (this.part()?.colors.find((c) => c.colorId === id) ?? null);
  });

  protected readonly savingColorId = signal<number | null>(null);
  protected readonly statusMessage = signal<string | null>(null);
  protected readonly errorMessage = signal<string | null>(null);

  protected readonly officialStoreLabels = OFFICIAL_STORE_LABELS;
  protected readonly maxLoose = MAX_LOOSE_QUANTITY;

  protected years(from: number | null, to: number | null): string {
    if (from === null || to === null) return 'mai in un set';
    return from === to ? `${from}` : `${from}–${to}`;
  }

  protected showMarket(color: PartColor): void {
    this.marketColorId.set(this.marketColorId() === color.colorId ? null : color.colorId);
  }

  protected async saveLoose(color: PartColor, rawValue: string): Promise<void> {
    const part = this.part();
    if (!part || color.colorId === null) return;

    this.statusMessage.set(null);
    this.errorMessage.set(null);

    const quantity = Number(rawValue);
    if (
      rawValue.trim() === '' ||
      !Number.isInteger(quantity) ||
      quantity < 0 ||
      quantity > MAX_LOOSE_QUANTITY
    ) {
      this.errorMessage.set(
        `Pezzi sfusi in ${color.name}: inserisci un numero intero tra 0 e ${MAX_LOOSE_QUANTITY}.`,
      );
      return;
    }

    if (quantity === color.owned.loose) return;

    this.savingColorId.set(color.colorId);
    try {
      const saved = await this.parts.setLoose(part.partNumber, color.colorId, quantity);
      this.part.update((current) => current && applyOwned(current, color.colorId!, saved.owned));
      this.statusMessage.set(`Pezzi sfusi in ${color.name} aggiornati.`);
    } catch (error) {
      this.errorMessage.set(toErrorMessage(error));
    } finally {
      this.savingColorId.set(null);
    }
  }
}

/** Sostituisce il posseduto di un colore e ricalcola i totali del pezzo. */
export function applyOwned(
  part: PartDetails,
  colorId: number,
  owned: PartColor['owned'],
): PartDetails {
  const colors = part.colors.map((c) => (c.colorId === colorId ? { ...c, owned } : c));
  const inSets = colors.reduce((sum, c) => sum + c.owned.inSets, 0);
  const loose = colors.reduce((sum, c) => sum + c.owned.loose, 0);
  return { ...part, colors, owned: { inSets, loose, total: inSets + loose } };
}
