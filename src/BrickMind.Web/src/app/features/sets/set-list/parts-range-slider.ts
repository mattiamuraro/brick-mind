import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';

export interface PartsRangeSelection {
  /** `null` = nessun limite inferiore. */
  min: number | null;
  /** `null` = nessun limite superiore. */
  max: number | null;
}

/**
 * Slider a doppio cursore per filtrare per numero di pezzi.
 * Sono due `input type="range"` nativi sovrapposti: tastiera e screen reader funzionano senza ARIA custom.
 * Un cursore al limite della scala equivale a "nessun limite".
 */
@Component({
  selector: 'bm-parts-range-slider',
  template: `
    <fieldset class="range-field">
      <legend>Numero di pezzi</legend>
      <div class="range-track" [style.--from]="fromPercent() + '%'" [style.--to]="toPercent() + '%'">
        <input
          type="range"
          [min]="floor()"
          [max]="ceil()"
          [step]="step()"
          [value]="low()"
          aria-label="Numero minimo di pezzi"
          [attr.aria-valuetext]="low() + ' pezzi'"
          (input)="onLowInput($event)"
        />
        <input
          type="range"
          [min]="floor()"
          [max]="ceil()"
          [step]="step()"
          [value]="high()"
          aria-label="Numero massimo di pezzi"
          [attr.aria-valuetext]="high() + ' pezzi'"
          (input)="onHighInput($event)"
        />
      </div>
      <p class="range-values">{{ low() }} – {{ high() }} pezzi</p>
    </fieldset>
  `,
  styleUrl: './parts-range-slider.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PartsRangeSlider {
  readonly floor = input.required<number>();
  readonly ceil = input.required<number>();
  readonly value = input<PartsRangeSelection>({ min: null, max: null });
  readonly valueChange = output<PartsRangeSelection>();

  /** Circa 200 passi sull'intera scala, così anche collezioni molto ampie restano utilizzabili. */
  protected readonly step = computed(() => Math.max(1, Math.round((this.ceil() - this.floor()) / 200)));

  protected readonly low = computed(() => this.clamp(this.value().min ?? this.floor()));
  protected readonly high = computed(() => Math.max(this.low(), this.clamp(this.value().max ?? this.ceil())));

  protected readonly fromPercent = computed(() => this.percent(this.low()));
  protected readonly toPercent = computed(() => this.percent(this.high()));

  protected onLowInput(event: Event): void {
    const low = Math.min(Number((event.target as HTMLInputElement).value), this.high());
    (event.target as HTMLInputElement).value = String(low);
    this.emit(low, this.high());
  }

  protected onHighInput(event: Event): void {
    const high = Math.max(Number((event.target as HTMLInputElement).value), this.low());
    (event.target as HTMLInputElement).value = String(high);
    this.emit(this.low(), high);
  }

  private emit(low: number, high: number): void {
    this.valueChange.emit({
      min: low <= this.floor() ? null : low,
      max: high >= this.ceil() ? null : high,
    });
  }

  private clamp(value: number): number {
    return Math.min(Math.max(value, this.floor()), this.ceil());
  }

  private percent(value: number): number {
    const span = this.ceil() - this.floor();
    return span === 0 ? 0 : ((value - this.floor()) / span) * 100;
  }
}
