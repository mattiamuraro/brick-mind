import { CurrencyPipe, DecimalPipe } from '@angular/common';
import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, input } from '@angular/core';

import { PartColor, PartMarket as PartMarketResponse } from '../parts.models';

/**
 * Disponibilità di un pezzo, in un colore, presso i venditori terzi (offerte attive su BrickLink):
 * caricata solo quando l'utente la chiede, perché interroga un servizio esterno.
 */
@Component({
  selector: 'bm-part-market',
  imports: [CurrencyPipe, DecimalPipe],
  template: `
    <h3 class="title" id="market-title">
      Venditori non ufficiali · <span class="color-name">{{ color().name }}</span>
    </h3>

    @if (market.isLoading()) {
      <p role="status">Ricerca delle offerte in corso…</p>
    } @else if (market.error()) {
      <p class="alert alert-error" role="alert">
        Impossibile leggere le offerte in questo momento.
      </p>
      <button type="button" class="btn btn-secondary" (click)="market.reload()">Riprova</button>
    } @else if (market.hasValue()) {
      @let value = market.value();
      @if (!value.configured) {
        <p class="hint">
          La disponibilità sul mercato richiede le credenziali BrickLink (non configurate).
        </p>
      } @else if (value.availability; as availability) {
        <dl class="stock">
          @for (
            row of [
              { label: 'Nuovo', stock: availability.new },
              { label: 'Usato', stock: availability.used },
            ];
            track row.label
          ) {
            <div class="stock-row">
              <dt>{{ row.label }}</dt>
              <dd>
                @if (row.stock; as stock) {
                  {{ stock.quantity | number }} pezzi in {{ stock.lots | number }}
                  {{ stock.lots === 1 ? 'inserzione' : 'inserzioni' }}
                  @if (stock.averagePrice !== null) {
                    · in media
                    {{
                      stock.averagePrice | currency: availability.currency : 'symbol' : '1.2-3'
                    }}
                    l'uno
                  }
                } @else {
                  Nessuna offerta
                }
              </dd>
            </div>
          }
        </dl>
        <p class="hint">Fonte: {{ availability.source }}.</p>
      } @else {
        <p>Nessun venditore offre questo pezzo in questo colore.</p>
      }
      @if (value.url; as url) {
        <a [href]="url" target="_blank" rel="noopener noreferrer">Vedi le offerte su BrickLink</a>
      }
    }
  `,
  styles: `
    :host {
      display: block;
      margin-top: 1rem;
      padding: 1rem 1.25rem;
      border: 1px solid var(--bm-border);
      border-radius: var(--bm-radius);
    }

    .title {
      margin: 0 0 0.75rem;
      font-size: 1.05rem;
    }

    .stock {
      margin: 0 0 0.5rem;
    }

    .stock-row {
      display: flex;
      gap: 0.75rem;
      padding: 0.25rem 0;
    }

    dt {
      min-width: 4rem;
      font-weight: 600;
    }

    dd {
      margin: 0;
    }

    .hint {
      margin: 0 0 0.5rem;
      font-size: 0.875rem;
      color: var(--bm-text-muted);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PartMarket {
  readonly partNumber = input.required<string>();
  /** Colore del catalogo (con `colorId`). */
  readonly color = input.required<PartColor>();

  protected readonly market = httpResource<PartMarketResponse>(() => {
    const colorId = this.color().colorId;
    return colorId === null
      ? undefined
      : `/api/parts/${encodeURIComponent(this.partNumber())}/colors/${colorId}/market`;
  });
}
