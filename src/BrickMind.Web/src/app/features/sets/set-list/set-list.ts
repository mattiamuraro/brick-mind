import { DecimalPipe, DOCUMENT } from '@angular/common';
import { httpResource } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  linkedSignal,
  signal,
  untracked,
} from '@angular/core';
import { takeUntilDestroyed, toObservable, toSignal } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { debounceTime, map } from 'rxjs';

import {
  DEFAULT_FILTERS,
  filtersFromQueryParams,
  filtersToApiParams,
  filtersToQueryParams,
  hasActiveFilters,
} from '../set-filters';
import { SetFilters, UserSetList } from '../sets.models';
import { AvailabilityBadge } from '../shared/availability-badge';
import { SetImage } from '../shared/set-image';
import { PartsRangeSelection, PartsRangeSlider } from './parts-range-slider';

export type ViewMode = 'list' | 'grid';

export const VIEW_MODE_STORAGE_KEY = 'bm.sets.view';
const FILTER_DEBOUNCE_MS = 300;

/**
 * Elenco della collezione con due modalità (elenco testuale / griglia con immagini grandi).
 * I filtri sono riflessi nella query string e applicati lato server da GET /api/sets.
 */
@Component({
  selector: 'bm-set-list',
  imports: [ReactiveFormsModule, RouterLink, DecimalPipe, PartsRangeSlider, AvailabilityBadge, SetImage],
  templateUrl: './set-list.html',
  styleUrl: './set-list.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SetList {
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly storage = inject(DOCUMENT).defaultView?.localStorage;

  private readonly initial = filtersFromQueryParams(this.route.snapshot.queryParams);

  protected readonly form = inject(NonNullableFormBuilder).group({
    setNumber: [this.initial.setNumber, Validators.maxLength(20)],
    name: [this.initial.name, Validators.maxLength(256)],
    availability: [this.initial.availability],
    sort: [this.initial.sort],
  });

  private readonly formValue = toSignal(
    this.form.valueChanges.pipe(
      debounceTime(FILTER_DEBOUNCE_MS),
      map(() => this.form.getRawValue()),
    ),
    { initialValue: this.form.getRawValue() },
  );

  /** Selezione corrente dello slider (aggiornata subito, per un feedback visivo immediato). */
  protected readonly partsSelection = signal<PartsRangeSelection>({
    min: this.initial.minParts,
    max: this.initial.maxParts,
  });

  private readonly debouncedParts = toSignal(
    toObservable(this.partsSelection).pipe(debounceTime(FILTER_DEBOUNCE_MS)),
    { initialValue: this.partsSelection() },
  );

  /** Pagina corrente: torna a 1 ogni volta che cambiano i filtri. */
  protected readonly page = linkedSignal<unknown, number>({
    source: () => [this.formValue(), this.debouncedParts()],
    computation: (_, previous) => (previous === undefined ? this.initial.page : 1),
  });

  protected readonly filters = computed<SetFilters>(() => ({
    ...this.formValue(),
    minParts: this.debouncedParts().min,
    maxParts: this.debouncedParts().max,
    page: this.page(),
  }));

  protected readonly hasActiveFilters = computed(() => hasActiveFilters(this.filters()));

  protected readonly sets = httpResource<UserSetList>(() => ({
    url: '/api/sets',
    params: filtersToApiParams(this.filters()),
  }));

  /** Ultimo risultato caricato: resta visibile durante il caricamento della pagina successiva. */
  protected readonly result = linkedSignal<UserSetList | undefined, UserSetList | undefined>({
    source: () => (this.sets.hasValue() ? this.sets.value() : undefined),
    computation: (value, previous) => value ?? previous?.value,
  });

  /** Limiti dello slider: min/max dei pezzi nell'intera collezione. */
  protected readonly partsBounds = computed(() => {
    const range = this.result()?.partsRange;
    return range && range.max > range.min ? range : null;
  });

  protected readonly totalPages = computed(() => {
    const result = this.result();
    return result ? Math.max(1, Math.ceil(result.totalCount / result.pageSize)) : 1;
  });

  protected readonly viewMode = signal<ViewMode>(this.readViewMode());

  constructor() {
    // Mantiene la query string allineata ai filtri (link condivisibili, ritorno dal dettaglio).
    effect(() => {
      const queryParams = filtersToQueryParams(this.filters());
      untracked(() => void this.router.navigate([], { relativeTo: this.route, queryParams, replaceUrl: true }));
    });

    // Ricorda l'ultima modalità di visualizzazione scelta.
    toObservable(this.viewMode)
      .pipe(takeUntilDestroyed())
      .subscribe((mode) => this.storage?.setItem(VIEW_MODE_STORAGE_KEY, mode));
  }

  protected setViewMode(mode: ViewMode): void {
    this.viewMode.set(mode);
  }

  protected goToPage(page: number): void {
    this.page.set(Math.min(Math.max(page, 1), this.totalPages()));
  }

  protected resetFilters(): void {
    // L'ordinamento non è un filtro: resta quello scelto.
    const { setNumber, name, availability } = DEFAULT_FILTERS;
    this.form.patchValue({ setNumber, name, availability });
    this.partsSelection.set({ min: null, max: null });
  }

  private readViewMode(): ViewMode {
    try {
      return this.storage?.getItem(VIEW_MODE_STORAGE_KEY) === 'grid' ? 'grid' : 'list';
    } catch {
      return 'list';
    }
  }
}
