import { CurrencyPipe, DecimalPipe, formatNumber } from '@angular/common';
import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, LOCALE_ID, computed, inject, input } from '@angular/core';

import { SetPriceComparison as PriceComparison } from '../sets.models';

export type PriceKind = 'retail' | 'collector-new' | 'collector-used' | 'loose';

export interface PriceRow {
  kind: PriceKind;
  label: string;
  amount: number | null;
  currency: string;
  /** Provenienza del dato, mostrata sotto l'importo. */
  note: string;
  /** Larghezza della barra in percentuale sul prezzo più alto; `null` se non confrontabile. */
  barPercent: number | null;
  /** Differenza percentuale rispetto al listino (stessa valuta); `null` se non calcolabile. */
  deltaPercent: number | null;
}

/**
 * Confronto tra prezzo di listino LEGO, prezzo medio tra collezionisti (nuovo e usato) e costo
 * dei pezzi comprati sfusi. Carica i prezzi in autonomia a partire dal numero del set.
 */
@Component({
  selector: 'bm-set-price-comparison',
  imports: [CurrencyPipe, DecimalPipe],
  templateUrl: './set-price-comparison.html',
  styleUrl: './set-price-comparison.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SetPriceComparison {
  private readonly locale = inject(LOCALE_ID);

  readonly setNumber = input.required<string>();
  /** `true` se il set è fuori produzione: il prezzo dei collezionisti diventa il riferimento. */
  readonly retired = input(false);
  readonly headingLevel = input<3 | 4>(3);

  protected readonly prices = httpResource<PriceComparison>(
    () => `/api/catalog/sets/${encodeURIComponent(this.setNumber())}/prices`,
  );

  protected readonly rows = computed<PriceRow[]>(() => {
    if (!this.prices.hasValue()) {
      return [];
    }

    const { retail, collector, looseParts } = this.prices.value();
    const collectorCurrency = collector?.currency ?? looseParts.currency;
    const rows: Omit<PriceRow, 'barPercent' | 'deltaPercent'>[] = [
      {
        kind: 'retail',
        label: 'Listino ufficiale LEGO',
        amount: retail?.amount ?? null,
        currency: retail?.currency ?? looseParts.currency,
        note: retail
          ? `${this.retired() ? 'Ultimo prezzo di listino' : 'Prezzo di listino'} su LEGO.com (${retail.region})`
          : 'Prezzo di listino non disponibile',
      },
      {
        kind: 'collector-new',
        label: 'Collezionisti, nuovo',
        amount: collector?.newAverage ?? null,
        currency: collectorCurrency,
        note: collector?.newAverage != null
          ? `Media di ${salesLabel(collector.newSales)} · ${collector.source}`
          : 'Nessuna vendita recente rilevata',
      },
      {
        kind: 'collector-used',
        label: 'Collezionisti, usato',
        amount: collector?.usedAverage ?? null,
        currency: collectorCurrency,
        note: collector?.usedAverage != null
          ? `Media di ${salesLabel(collector.usedSales)} · ${collector.source}`
          : 'Nessuna vendita recente rilevata',
      },
      {
        kind: 'loose',
        label: 'Pezzi sfusi',
        amount: looseParts.amount,
        currency: looseParts.currency,
        note: this.looseNote(looseParts.partCount, looseParts.estimatedPartCount),
      },
    ];

    // Barre e differenze hanno senso solo tra importi nella stessa valuta (quella dei pezzi sfusi).
    const reference = looseParts.currency;
    const comparable = rows.filter((r) => r.amount !== null && r.currency === reference).map((r) => r.amount!);
    const max = Math.max(...comparable);
    const retailAmount = retail && retail.currency === reference ? retail.amount : null;

    return rows.map((row) => {
      const isComparable = row.amount !== null && row.currency === reference;
      return {
        ...row,
        barPercent: isComparable && max > 0 ? Math.max(2, (row.amount! / max) * 100) : null,
        deltaPercent:
          isComparable && row.kind !== 'retail' && retailAmount
            ? ((row.amount! - retailAmount) / retailAmount) * 100
            : null,
      };
    });
  });

  /** Opzione più economica tra quelle confrontabili. */
  protected readonly cheapest = computed(() => {
    const candidates = this.rows().filter((r) => r.barPercent !== null);
    return candidates.length > 1
      ? candidates.reduce((best, row) => (row.amount! < best.amount! ? row : best))
      : null;
  });

  protected readonly hasMarketPrices = computed(() => {
    const value = this.prices.hasValue() ? this.prices.value() : null;
    return !!value && (value.retail !== null || value.collector !== null);
  });

  private looseNote(partCount: number, estimated: number): string {
    const format = (n: number) => formatNumber(n, this.locale, '1.0-0');
    const base = `Stima Pick a Brick su ${format(partCount)} pezzi`;
    return estimated > 0 ? `${base}, di cui ${format(estimated)} al prezzo medio` : base;
  }
}

function salesLabel(count: number): string {
  return count === 1 ? '1 vendita' : `${count} vendite`;
}
