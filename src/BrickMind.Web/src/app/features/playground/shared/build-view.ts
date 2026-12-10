import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, input, signal } from '@angular/core';

import { buildImageUrl, modelDownloadUrl } from '../build-files';
import { Build, BuildPart } from '../playground.models';

/**
 * Progetto completo: modello finito, distinta dei pezzi (con eventuale confronto con la collezione)
 * e istruzioni passo passo con l'immagine di ogni passo. Se la distinta include il confronto mostra
 * posseduti e mancanti, e si può filtrare sui soli mancanti.
 */
@Component({
  selector: 'bm-build-view',
  imports: [DecimalPipe],
  templateUrl: './build-view.html',
  styleUrl: './build-view.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class BuildView {
  readonly build = input.required<Build>();
  readonly projectId = input.required<string>();

  protected readonly modelImage = computed(() => buildImageUrl(this.projectId(), this.build().version));
  protected readonly downloadUrl = computed(() => modelDownloadUrl(this.projectId()));
  protected readonly fileName = computed(() => `${this.build().title}.ldr`);

  /** Immagini che non si sono caricate (es. motore non raggiungibile): si nascondono. */
  protected readonly brokenImages = signal<ReadonlySet<string>>(new Set());

  protected readonly onlyMissing = signal(false);

  protected readonly availability = computed(() => this.build().availability);

  protected readonly visibleParts = computed(() => {
    const parts = this.build().parts;
    return this.onlyMissing() ? parts.filter((p) => (p.missingQuantity ?? 0) > 0) : parts;
  });

  protected isMissing(part: BuildPart): boolean {
    return (part.missingQuantity ?? 0) > 0;
  }

  protected swatch(part: BuildPart): string | null {
    return part.colorRgb ? `#${part.colorRgb}` : null;
  }

  protected stepImage(step: number): string {
    return buildImageUrl(this.projectId(), this.build().version, step);
  }

  protected imageFailed(url: string): void {
    this.brokenImages.update((broken) => new Set(broken).add(url));
  }

  protected toggleOnlyMissing(event: Event): void {
    this.onlyMissing.set((event.target as HTMLInputElement).checked);
  }
}
