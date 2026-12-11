import { DatePipe, DecimalPipe } from '@angular/common';
import { httpResource } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  linkedSignal,
  untracked,
} from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { debounceTime, map } from 'rxjs';

import { storedSignal } from '../../../core/storage/stored-signal';
import { SetImage } from '../../sets/shared/set-image';
import { PartScanner } from '../part-scanner/part-scanner';
import {
  DEFAULT_PART_FILTERS,
  hasActivePartFilters,
  partFiltersFromQueryParams,
  partFiltersToApiParams,
  partFiltersToQueryParams,
} from '../part-filters';
import { PartCategory, PartFilters, PartList as PartListResponse } from '../parts.models';
import { PartStatusBadge } from '../shared/part-status-badge';

export type PartViewMode = 'list' | 'grid';

export const PART_VIEW_MODE_STORAGE_KEY = 'bm.parts.view';
const FILTER_DEBOUNCE_MS = 300;

/**
 * Catalogo di tutti i pezzi, in produzione e ritirati, con la quantità posseduta. I filtri sono riflessi
 * nella query string e applicati lato server da GET /api/parts (il catalogo ha decine di migliaia di pezzi).
 */
@Component({
  selector: 'bm-part-list',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    DatePipe,
    DecimalPipe,
    PartScanner,
    PartStatusBadge,
    SetImage,
  ],
  templateUrl: './part-list.html',
  styleUrls: ['./part-list.scss', './part-list-table.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PartList {
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  private readonly initial = partFiltersFromQueryParams(this.route.snapshot.queryParams);

  protected readonly form = inject(NonNullableFormBuilder).group({
    search: [this.initial.search, Validators.maxLength(100)],
    // Le <option> hanno valori testuali: '' = tutte le categorie.
    category: [this.initial.categoryId?.toString() ?? ''],
    status: [this.initial.status],
    owned: [this.initial.owned],
    sort: [this.initial.sort],
  });

  private readonly formValue = toSignal(
    this.form.valueChanges.pipe(
      debounceTime(FILTER_DEBOUNCE_MS),
      map(() => this.form.getRawValue()),
    ),
    { initialValue: this.form.getRawValue() },
  );

  /** Pagina corrente: torna a 1 ogni volta che cambiano i filtri. */
  protected readonly page = linkedSignal<unknown, number>({
    source: () => this.formValue(),
    computation: (_, previous) => (previous === undefined ? this.initial.page : 1),
  });

  protected readonly filters = computed<PartFilters>(() => {
    const { search, category, status, owned, sort } = this.formValue();
    return {
      search,
      categoryId: category === '' ? null : Number(category),
      status,
      owned,
      sort,
      page: this.page(),
    };
  });

  protected readonly hasActiveFilters = computed(() => hasActivePartFilters(this.filters()));

  protected readonly parts = httpResource<PartListResponse>(() => ({
    url: '/api/parts',
    params: partFiltersToApiParams(this.filters()),
  }));

  protected readonly categories = httpResource<PartCategory[]>(() => '/api/parts/categories', {
    defaultValue: [],
  });

  /** Ultimo risultato caricato: resta visibile durante il caricamento della pagina successiva. */
  protected readonly result = linkedSignal<
    PartListResponse | undefined,
    PartListResponse | undefined
  >({
    source: () => (this.parts.hasValue() ? this.parts.value() : undefined),
    computation: (value, previous) => value ?? previous?.value,
  });

  protected readonly totalPages = computed(() => {
    const result = this.result();
    return result ? Math.max(1, Math.ceil(result.totalCount / result.pageSize)) : 1;
  });

  protected readonly viewMode = storedSignal<PartViewMode>(
    PART_VIEW_MODE_STORAGE_KEY,
    ['list', 'grid'],
    'list',
  );

  constructor() {
    // Mantiene la query string allineata ai filtri (link condivisibili, ritorno dal dettaglio).
    effect(() => {
      const queryParams = partFiltersToQueryParams(this.filters());
      untracked(
        () =>
          void this.router.navigate([], { relativeTo: this.route, queryParams, replaceUrl: true }),
      );
    });
  }

  protected setViewMode(mode: PartViewMode): void {
    this.viewMode.set(mode);
  }

  protected goToPage(page: number): void {
    this.page.set(Math.min(Math.max(page, 1), this.totalPages()));
  }

  /** Ricerca testuale proposta dal riconoscimento da foto: azzera gli altri filtri per non nascondere risultati. */
  protected searchRecognized(text: string): void {
    const { status, owned } = DEFAULT_PART_FILTERS;
    this.form.patchValue({ search: text, category: '', status, owned });
  }

  protected resetFilters(): void {
    // L'ordinamento non è un filtro: resta quello scelto.
    const { search, status, owned } = DEFAULT_PART_FILTERS;
    this.form.patchValue({ search, category: '', status, owned });
  }

  protected years(from: number | null, to: number | null): string {
    if (from === null || to === null) return '–';
    return from === to ? `${from}` : `${from}–${to}`;
  }
}
