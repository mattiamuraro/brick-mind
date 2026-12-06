import { NgOptimizedImage } from '@angular/common';
import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/**
 * Immagine di un set (o di un pezzo) in modalità "fill": occupa il contenitore e mantiene le
 * proporzioni originali. Senza URL mostra un segnaposto a forma di mattoncino.
 */
@Component({
  selector: 'bm-set-image',
  imports: [NgOptimizedImage],
  template: `
    @if (src(); as url) {
      <img [ngSrc]="url" fill [alt]="alt()" [priority]="priority()" />
    } @else {
      <span class="placeholder" role="img" [attr.aria-label]="alt() || null" [attr.aria-hidden]="alt() ? null : true">
        <span class="stud"></span><span class="stud"></span>
      </span>
    }
  `,
  styles: `
    :host {
      position: relative;
      display: block;
      overflow: hidden;
      background: var(--bm-image-bg);
      border-radius: inherit;
    }

    img {
      object-fit: contain;
    }

    .placeholder {
      position: absolute;
      inset: 0;
      display: flex;
      align-items: center;
      justify-content: center;
      gap: 12%;
    }

    .stud {
      width: 22%;
      aspect-ratio: 1;
      border-radius: 50%;
      background: var(--bm-border);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SetImage {
  readonly src = input<string | null>(null);
  /** Testo alternativo; vuoto se l'immagine è decorativa (il nome è già nel testo vicino). */
  readonly alt = input('');
  readonly priority = input(false);
}
