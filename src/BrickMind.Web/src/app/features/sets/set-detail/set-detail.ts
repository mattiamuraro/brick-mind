import { HttpErrorResponse, httpResource } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  linkedSignal,
  signal,
} from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';

import { toErrorMessage } from '../../../core/http/problem-details';
import { CatalogSet, UserSet } from '../sets.models';
import { SetsService } from '../sets.service';
import { SetScanner } from '../set-scanner/set-scanner';
import { SetCatalogView } from '../shared/set-catalog-view';
import { SetPriceComparison } from '../shared/set-price-comparison';

/** Numero di set: cifre/lettere con variante opzionale (es. 75192 o 75192-1). */
export const SET_NUMBER_PATTERN = /^\s*[A-Za-z0-9]+(-[A-Za-z0-9]+)?(-\d+)?\s*$/;

export const MAX_QUANTITY = 999;
export const NOTES_MAX_LENGTH = 2000;

interface NavigationState {
  message?: string;
}

/**
 * Registrazione (rotta /sets/new) e modifica (rotta /sets/:id) di un set della collezione.
 * In creazione basta il numero del set: nome, foto, pezzi e disponibilità arrivano dal catalogo.
 */
@Component({
  selector: 'bm-set-detail',
  imports: [ReactiveFormsModule, RouterLink, SetCatalogView, SetPriceComparison, SetScanner],
  templateUrl: './set-detail.html',
  styleUrl: './set-detail.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SetDetail {
  private readonly router = inject(Router);
  private readonly sets = inject(SetsService);
  private readonly fb = inject(NonNullableFormBuilder);

  /** Id dalla rotta (assente in creazione). */
  readonly id = input<string>();

  protected readonly isNew = computed(() => !this.id());

  // --- Modifica ---
  protected readonly userSetResource = httpResource<UserSet>(() => {
    const id = this.id();
    return id ? `/api/sets/${encodeURIComponent(id)}` : undefined;
  });

  /** Set corrente: quello caricato, poi sostituito dalle risposte di salvataggio. */
  protected readonly userSet = linkedSignal(() =>
    this.userSetResource.hasValue() ? this.userSetResource.value() : undefined,
  );

  protected readonly notFound = computed(() => {
    const error = this.userSetResource.error();
    return error instanceof HttpErrorResponse && error.status === 404;
  });

  // --- Creazione: ricerca nel catalogo ---
  protected readonly lookupForm = this.fb.group({
    setNumber: ['', [Validators.required, Validators.pattern(SET_NUMBER_PATTERN)]],
  });
  protected readonly lookupSubmitted = signal(false);
  protected readonly lookingUp = signal(false);
  protected readonly lookupError = signal<string | null>(null);
  protected readonly preview = signal<CatalogSet | null>(null);

  /** Dati del catalogo mostrati: anteprima in creazione, set salvato in modifica. */
  protected readonly catalogSet = computed(() => (this.isNew() ? this.preview() : (this.userSet()?.set ?? null)));

  // --- Dati personali (quantità, note) ---
  protected readonly detailsForm = this.fb.group({
    quantity: [1, [Validators.required, Validators.min(1), Validators.max(MAX_QUANTITY)]],
    notes: ['', Validators.maxLength(NOTES_MAX_LENGTH)],
  });
  protected readonly detailsSubmitted = signal(false);

  protected readonly busy = signal<'save' | 'refresh' | 'delete' | null>(null);
  protected readonly confirmingDelete = signal(false);
  protected readonly errorMessage = signal<string | null>(null);
  protected readonly statusMessage = signal<string | null>(
    (this.router.currentNavigation()?.extras.state as NavigationState | undefined)?.message ?? null,
  );

  protected readonly title = computed(() => {
    if (this.isNew()) return 'Registra un set';
    return this.userSet()?.set.name ?? 'Dettaglio set';
  });

  constructor() {
    // Popola il form con i dati salvati quando il set viene caricato.
    effect(() => {
      const userSet = this.userSetResource.hasValue() ? this.userSetResource.value() : undefined;
      if (userSet) {
        this.detailsForm.reset({ quantity: userSet.quantity, notes: userSet.notes ?? '' });
      }
    });
  }

  protected showLookupError(): boolean {
    const control = this.lookupForm.controls.setNumber;
    return control.invalid && (control.touched || this.lookupSubmitted());
  }

  protected showDetailsError(control: 'quantity' | 'notes'): boolean {
    const c = this.detailsForm.controls[control];
    return c.invalid && (c.touched || this.detailsSubmitted());
  }

  protected async lookup(): Promise<void> {
    this.lookupSubmitted.set(true);
    this.lookupError.set(null);

    if (this.lookupForm.invalid) {
      this.lookupForm.markAllAsTouched();
      return;
    }

    this.lookingUp.set(true);
    this.preview.set(null);
    try {
      this.preview.set(await this.sets.lookup(this.lookupForm.getRawValue().setNumber));
    } catch (error) {
      this.lookupError.set(toErrorMessage(error));
    } finally {
      this.lookingUp.set(false);
    }
  }

  /** Set scelto tra quelli riconosciuti dalla foto: si carica l'anteprima da confermare. */
  protected async selectRecognized(setNumber: string): Promise<void> {
    this.lookupForm.setValue({ setNumber });
    await this.lookup();
    if (this.preview()) {
      document.getElementById('catalog-title')?.scrollIntoView?.({ behavior: 'smooth', block: 'start' });
    }
  }

  protected async save(): Promise<void> {
    this.detailsSubmitted.set(true);
    this.errorMessage.set(null);
    this.statusMessage.set(null);

    if (this.detailsForm.invalid) {
      this.detailsForm.markAllAsTouched();
      return;
    }

    const { quantity, notes } = this.detailsForm.getRawValue();
    this.busy.set('save');
    try {
      const current = this.userSet();
      if (current) {
        this.applySaved(await this.sets.update(current.id, { quantity, notes: notes || null, refreshCatalog: false }));
        this.statusMessage.set('Modifiche salvate.');
      } else {
        const preview = this.preview();
        if (!preview) return;
        const created = await this.sets.create({ setNumber: preview.setNumber, quantity, notes: notes || null });
        await this.router.navigate(['/sets', created.id], {
          replaceUrl: true,
          state: { message: `${created.set.name} è stato aggiunto alla tua collezione.` } satisfies NavigationState,
        });
      }
    } catch (error) {
      this.errorMessage.set(toErrorMessage(error));
    } finally {
      this.busy.set(null);
    }
  }

  /** Rilegge dal catalogo esterno nome, foto, pezzi e disponibilità. */
  protected async refreshCatalog(): Promise<void> {
    const current = this.userSet();
    if (!current) return;

    this.errorMessage.set(null);
    this.statusMessage.set(null);
    this.busy.set('refresh');
    try {
      this.applySaved(
        await this.sets.update(current.id, { quantity: current.quantity, notes: current.notes, refreshCatalog: true }),
      );
      this.statusMessage.set('Dati del catalogo aggiornati.');
    } catch (error) {
      this.errorMessage.set(toErrorMessage(error));
    } finally {
      this.busy.set(null);
    }
  }

  protected async delete(): Promise<void> {
    const current = this.userSet();
    if (!current) return;

    this.errorMessage.set(null);
    this.busy.set('delete');
    try {
      await this.sets.delete(current.id);
      await this.router.navigate(['/sets']);
    } catch (error) {
      this.errorMessage.set(toErrorMessage(error));
      this.confirmingDelete.set(false);
    } finally {
      this.busy.set(null);
    }
  }

  private applySaved(saved: UserSet): void {
    this.userSet.set(saved);
    this.detailsForm.reset({ quantity: saved.quantity, notes: saved.notes ?? '' });
    this.detailsSubmitted.set(false);
  }
}
