import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';

import { toErrorMessage } from '../../../core/http/problem-details';
import { PlaygroundService } from '../playground.service';
import { MESSAGE_MAX_LENGTH } from '../shared/chat-panel';

export type PartsSource = 'any' | 'owned';

/**
 * Avvio di un progetto (rotta /playground/new): l'utente descrive l'idea e sceglie quali pezzi usare.
 * Il progetto si apre subito; il portale risponde in background con le prime domande, mostrate
 * nell'area di lavoro del progetto.
 */
@Component({
  selector: 'bm-new-project',
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './new-project.html',
  styleUrl: './new-project.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class NewProject {
  private readonly router = inject(Router);
  private readonly playground = inject(PlaygroundService);

  protected readonly maxLength = MESSAGE_MAX_LENGTH;

  protected readonly form = inject(NonNullableFormBuilder).group({
    idea: ['', [Validators.required, Validators.maxLength(MESSAGE_MAX_LENGTH)]],
    partsSource: ['any' as PartsSource],
    highlightMissingParts: [true],
  });

  private readonly partsSource = toSignal(this.form.controls.partsSource.valueChanges, {
    initialValue: this.form.controls.partsSource.value,
  });

  /** L'evidenziazione si sceglie solo senza vincolo: con i soli pezzi propri il confronto è sempre attivo. */
  protected readonly canChooseHighlight = computed(() => this.partsSource() === 'any');

  protected readonly submitted = signal(false);
  protected readonly creating = signal(false);
  protected readonly errorMessage = signal<string | null>(null);

  protected showIdeaError(): boolean {
    const control = this.form.controls.idea;
    return control.invalid && (control.touched || this.submitted());
  }

  protected async create(): Promise<void> {
    this.submitted.set(true);
    this.errorMessage.set(null);

    const { idea, partsSource, highlightMissingParts } = this.form.getRawValue();
    if (this.form.invalid || !idea.trim()) {
      this.form.markAllAsTouched();
      return;
    }

    const useOwnedPartsOnly = partsSource === 'owned';
    this.creating.set(true);
    try {
      const project = await this.playground.create({
        idea: idea.trim(),
        useOwnedPartsOnly,
        highlightMissingParts: useOwnedPartsOnly || highlightMissingParts,
      });
      await this.router.navigate(['/playground', project.id], { replaceUrl: true });
    } catch (error) {
      this.errorMessage.set(toErrorMessage(error));
    } finally {
      this.creating.set(false);
    }
  }
}
