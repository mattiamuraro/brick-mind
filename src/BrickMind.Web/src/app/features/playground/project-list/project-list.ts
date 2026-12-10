import { DatePipe, DecimalPipe, DOCUMENT } from '@angular/common';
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

import { buildImageUrl, previewImageUrl } from '../build-files';
import { PlaygroundProjectList, PlaygroundProjectListItem, ProjectFilters } from '../playground.models';
import { PlaygroundJobs } from '../playground-jobs';
import {
  DEFAULT_PROJECT_FILTERS,
  hasActiveProjectFilters,
  projectFiltersFromQueryParams,
  projectFiltersToApiParams,
  projectFiltersToQueryParams,
} from '../project-filters';
import { ProjectStatusBadge } from '../shared/project-status-badge';

export type ViewMode = 'list' | 'grid';

export const PROJECT_VIEW_MODE_STORAGE_KEY = 'bm.playground.view';
const FILTER_DEBOUNCE_MS = 300;

/** Colore di copertina dei progetti senza un colore principale noto. */
const DEFAULT_COVER = '#d0d0cc';

/**
 * Elenco dei progetti del Playground con due modalità (elenco / griglia).
 * I filtri sono riflessi nella query string e applicati lato server da GET /api/playground/projects.
 */
@Component({
  selector: 'bm-project-list',
  imports: [ReactiveFormsModule, RouterLink, DecimalPipe, DatePipe, ProjectStatusBadge],
  templateUrl: './project-list.html',
  styleUrl: './project-list.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ProjectList {
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly storage = inject(DOCUMENT).defaultView?.localStorage;

  private readonly initial = projectFiltersFromQueryParams(this.route.snapshot.queryParams);

  protected readonly form = inject(NonNullableFormBuilder).group({
    title: [this.initial.title, Validators.maxLength(120)],
    status: [this.initial.status],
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

  protected readonly filters = computed<ProjectFilters>(() => ({ ...this.formValue(), page: this.page() }));

  protected readonly hasActiveFilters = computed(() => hasActiveProjectFilters(this.filters()));

  protected readonly projects = httpResource<PlaygroundProjectList>(() => ({
    url: '/api/playground/projects',
    params: projectFiltersToApiParams(this.filters()),
  }));

  /** Ultimo risultato caricato: resta visibile durante il caricamento della pagina successiva. */
  protected readonly result = linkedSignal<PlaygroundProjectList | undefined, PlaygroundProjectList | undefined>({
    source: () => (this.projects.hasValue() ? this.projects.value() : undefined),
    computation: (value, previous) => value ?? previous?.value,
  });

  protected readonly totalPages = computed(() => {
    const result = this.result();
    return result ? Math.max(1, Math.ceil(result.totalCount / result.pageSize)) : 1;
  });

  protected readonly viewMode = signal<ViewMode>(this.readViewMode());

  constructor() {
    effect(() => {
      const queryParams = projectFiltersToQueryParams(this.filters());
      untracked(() => void this.router.navigate([], { relativeTo: this.route, queryParams, replaceUrl: true }));
    });

    // Un lavoro del portale è cambiato (es. progetto pronto): stato e copertine vanno aggiornati.
    const jobs = inject(PlaygroundJobs);
    let seenVersion: number | undefined;
    effect(() => {
      const version = jobs.version();
      if (seenVersion !== undefined && version !== seenVersion) untracked(() => this.projects.reload());
      seenVersion = version;
    });

    toObservable(this.viewMode)
      .pipe(takeUntilDestroyed())
      .subscribe((mode) => this.storage?.setItem(PROJECT_VIEW_MODE_STORAGE_KEY, mode));
  }

  /** Progetti la cui immagine non si è caricata (es. completati prima del motore di costruzione). */
  private readonly brokenRenders = signal<ReadonlySet<string>>(new Set());

  /**
   * I progetti completi mostrano il modello finito, gli altri l'ultima anteprima; senza immagine
   * (o se non si carica) un mattoncino del colore principale.
   */
  protected showsRender(item: PlaygroundProjectListItem): boolean {
    return (item.status === 'completed' || item.previewVersion > 0) && !this.brokenRenders().has(item.id);
  }

  protected coverImage(item: PlaygroundProjectListItem): string {
    return item.status === 'completed'
      ? buildImageUrl(item.id, item.buildVersion)
      : previewImageUrl(item.id, item.previewVersion, item.useOwnedPartsOnly);
  }

  protected renderFailed(item: PlaygroundProjectListItem): void {
    this.brokenRenders.update((broken) => new Set(broken).add(item.id));
  }

  protected cover(item: PlaygroundProjectListItem): string {
    return item.coverColorRgb ? `#${item.coverColorRgb}` : DEFAULT_COVER;
  }

  protected setViewMode(mode: ViewMode): void {
    this.viewMode.set(mode);
  }

  protected goToPage(page: number): void {
    this.page.set(Math.min(Math.max(page, 1), this.totalPages()));
  }

  protected resetFilters(): void {
    const { title, status } = DEFAULT_PROJECT_FILTERS;
    this.form.patchValue({ title, status });
  }

  private readViewMode(): ViewMode {
    try {
      return this.storage?.getItem(PROJECT_VIEW_MODE_STORAGE_KEY) === 'list' ? 'list' : 'grid';
    } catch {
      return 'grid';
    }
  }
}
