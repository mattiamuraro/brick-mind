import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, input } from '@angular/core';

import { DesignDraft } from '../playground.models';

/** Riepilogo della bozza corrente: idea, scelte progettuali, ingombro, pezzi stimati e colori. */
@Component({
  selector: 'bm-draft-card',
  imports: [DecimalPipe],
  template: `
    <article class="draft" aria-labelledby="draft-title">
      <header>
        <h3 id="draft-title">{{ draft().title }}</h3>
        <p class="draft-version">Bozza n. {{ version() }}</p>
      </header>
      <p>{{ draft().summary }}</p>

      @if (draft().elements?.length) {
        <h4>Parti della costruzione</h4>
        <ul class="elements">
          @for (element of draft().elements; track element.id) {
            <li>
              {{ element.description }}
              @if (element.color) {
                <span class="element-color">({{ element.color }})</span>
              }
            </li>
          }
        </ul>
      }

      @if (draft().features.length) {
        <h4>Caratteristiche</h4>
        <ul class="features">
          @for (feature of draft().features; track $index) {
            <li>{{ feature }}</li>
          }
        </ul>
      }

      <dl class="facts">
        @if (draft().dimensions; as dimensions) {
          <div>
            <dt>Dimensioni</dt>
            <dd>{{ dimensions }}</dd>
          </div>
        }
        <div>
          <dt>Pezzi stimati</dt>
          <dd>{{ draft().estimatedPartCount | number }}</dd>
        </div>
        @if (draft().colors.length) {
          <div>
            <dt>Colori</dt>
            <dd>{{ draft().colors.join(', ') }}</dd>
          </div>
        }
      </dl>
    </article>
  `,
  styles: `
    header {
      display: flex;
      flex-wrap: wrap;
      align-items: baseline;
      justify-content: space-between;
      gap: 0.5rem;
    }
    h3 {
      margin: 0;
      font-size: 1.15rem;
    }
    h4 {
      margin: 1rem 0 0.25rem;
      font-size: 1rem;
    }
    .draft-version {
      margin: 0;
      font-size: 0.875rem;
      color: var(--bm-text-muted);
    }
    .features,
    .elements {
      margin: 0;
      padding-left: 1.25rem;
    }
    .element-color {
      color: var(--bm-text-muted);
    }
    .facts {
      display: flex;
      flex-wrap: wrap;
      gap: 0.75rem 2rem;
      margin: 1rem 0 0;
    }
    dt {
      font-size: 0.875rem;
      color: var(--bm-text-muted);
    }
    dd {
      margin: 0;
      font-weight: 600;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DraftCard {
  readonly draft = input.required<DesignDraft>();
  readonly version = input(1);
}
