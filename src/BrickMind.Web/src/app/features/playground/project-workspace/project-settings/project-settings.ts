import { ChangeDetectionStrategy, Component, computed, effect, inject, input, output, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';

import { PlaygroundProject, UpdateProjectRequest } from '../../playground.models';

export const TITLE_MAX_LENGTH = 120;

/**
 * Impostazioni di un progetto (titolo e vincoli sui pezzi) ed eliminazione. Il salvataggio e l'eliminazione
 * sono eseguiti dall'area di lavoro, che riceve gli eventi e aggiorna il progetto.
 */
@Component({
  selector: 'bm-project-settings',
  imports: [ReactiveFormsModule],
  templateUrl: './project-settings.html',
  styleUrl: './project-settings.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ProjectSettings {
  readonly project = input.required<PlaygroundProject>();
  /** Il progetto completo è in generazione: il vincolo sui pezzi non si può cambiare. */
  readonly building = input(false);
  /** Un'azione sul progetto è in corso: i pulsanti sono disabilitati. */
  readonly busy = input<string | null>(null);

  readonly save = output<UpdateProjectRequest>();
  readonly delete = output<void>();

  protected readonly titleMaxLength = TITLE_MAX_LENGTH;
  protected readonly confirmingDelete = signal(false);
  protected readonly isCompleted = computed(() => this.project().status === 'completed');

  protected readonly form = inject(NonNullableFormBuilder).group({
    title: ['', [Validators.required, Validators.maxLength(TITLE_MAX_LENGTH)]],
    useOwnedPartsOnly: [false],
    highlightMissingParts: [false],
  });

  private readonly useOwnedPartsOnly = toSignal(this.form.controls.useOwnedPartsOnly.valueChanges, {
    initialValue: false,
  });

  protected readonly canChooseHighlight = computed(() => !this.useOwnedPartsOnly());

  /** Impostazioni applicate per ultime al modulo: evita di cancellare le modifiche a ogni aggiornamento. */
  private appliedSettings: string | null = null;

  constructor() {
    effect(() => this.reset(this.project(), this.isCompleted() || this.building()));
  }

  /** Torna al pulsante "Elimina progetto" (es. eliminazione non riuscita). */
  cancelDelete(): void {
    this.confirmingDelete.set(false);
  }

  protected submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const { title, useOwnedPartsOnly, highlightMissingParts } = this.form.getRawValue();
    this.save.emit({
      title: title.trim(),
      useOwnedPartsOnly,
      highlightMissingParts: useOwnedPartsOnly || highlightMissingParts,
    });
  }

  protected showTitleError(): boolean {
    const control = this.form.controls.title;
    return control.invalid && control.touched;
  }

  private reset(project: PlaygroundProject, locked: boolean): void {
    const key = JSON.stringify([project.id, project.title, project.useOwnedPartsOnly, project.highlightMissingParts, locked]);
    if (key === this.appliedSettings) return;
    this.appliedSettings = key;

    this.form.reset({
      title: project.title,
      useOwnedPartsOnly: project.useOwnedPartsOnly,
      highlightMissingParts: project.highlightMissingParts,
    });
    // Il vincolo sui pezzi ha effetto sulla generazione: non si cambia durante né dopo.
    if (locked) {
      this.form.controls.useOwnedPartsOnly.disable();
    } else {
      this.form.controls.useOwnedPartsOnly.enable();
    }
  }
}
