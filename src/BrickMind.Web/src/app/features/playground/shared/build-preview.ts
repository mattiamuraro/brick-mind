import { ChangeDetectionStrategy, Component, computed, input, linkedSignal } from '@angular/core';

import { previewImageUrl } from '../build-files';

/**
 * Anteprima del risultato durante ideazione e bozza: lo schizzo 3D del portale trasformato in mattoncini
 * reali dal motore di costruzione. Serve a capire subito se la costruzione va nella direzione attesa.
 */
@Component({
  selector: 'bm-build-preview',
  template: `
    <figure class="preview" [attr.aria-busy]="updating()">
      @if (failed()) {
        <p class="preview-fallback" role="status">
          Anteprima non disponibile per questa versione. Puoi comunque continuare: la prossima risposta
          del portale ne proporrà una nuova.
        </p>
      } @else {
        <img [src]="src()" [alt]="'Anteprima di ' + title()" (error)="failed.set(true)" />
      }
      <figcaption>
        @if (updating()) {
          <span class="updating">Aggiornamento dell'anteprima…</span>
        } @else {
          Anteprima indicativa (n. {{ version() }}): il progetto completo partirà da questa forma.
        }
      </figcaption>
    </figure>
  `,
  styles: `
    .preview {
      margin: 0 0 1.25rem;
      padding: 0.75rem;
      background: var(--bm-image-bg);
      border: 1px solid var(--bm-border);
      border-radius: var(--bm-radius);
      text-align: center;

      &[aria-busy='true'] img {
        opacity: 0.5;
      }
    }

    img {
      max-width: 100%;
      height: auto;
      max-height: 18rem;
      transition: opacity 0.2s;
    }

    figcaption {
      margin-top: 0.5rem;
      font-size: 0.875rem;
      color: var(--bm-text-muted);
    }

    .updating {
      font-weight: 600;
    }

    .preview-fallback {
      margin: 1rem 0;
      color: var(--bm-text-muted);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class BuildPreview {
  readonly projectId = input.required<string>();
  readonly title = input.required<string>();
  /** Versione dello schizzo: cambia a ogni nuova anteprima. */
  readonly version = input.required<number>();
  readonly useOwnedPartsOnly = input(false);
  /** Il portale sta elaborando un messaggio o una bozza: l'anteprima sta per cambiare. */
  readonly updating = input(false);

  protected readonly src = computed(() => previewImageUrl(this.projectId(), this.version(), this.useOwnedPartsOnly()));

  /** Errore di caricamento dell'immagine corrente; una nuova versione riprova. */
  protected readonly failed = linkedSignal({ source: this.src, computation: () => false });
}
