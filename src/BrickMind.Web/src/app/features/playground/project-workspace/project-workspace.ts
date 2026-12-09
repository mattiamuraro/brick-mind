import { HttpErrorResponse, httpResource } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  untracked,
  input,
  linkedSignal,
  signal,
  viewChild,
} from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';

import { toErrorMessage } from '../../../core/http/problem-details';
import { JobKind, PlaygroundProject, isActiveJob } from '../playground.models';
import { PlaygroundJobs } from '../playground-jobs';
import { PlaygroundService } from '../playground.service';
import { BuildPreview } from '../shared/build-preview';
import { BuildView } from '../shared/build-view';
import { ChatPanel } from '../shared/chat-panel';
import { DraftCard } from '../shared/draft-card';
import { JobStatus } from '../shared/job-status';
import { ProjectStatusBadge } from '../shared/project-status-badge';

export const TITLE_MAX_LENGTH = 120;



type BusyAction = 'message' | 'draft' | 'build' | 'job' | 'save' | 'delete';

/**
 * Area di lavoro di un progetto (rotta /playground/:id): conversazione con il portale, anteprima
 * del risultato, bozza corrente, generazione del progetto completo e impostazioni sui pezzi.
 * Risposte, bozze e progetto completo arrivano in background: la pagina si aggiorna quando
 * {@link PlaygroundJobs} segnala che il lavoro del progetto è cambiato.
 */
@Component({
  selector: 'bm-project-workspace',
  imports: [ReactiveFormsModule, RouterLink, ChatPanel, DraftCard, BuildPreview, BuildView, JobStatus, ProjectStatusBadge],
  templateUrl: './project-workspace.html',
  styleUrl: './project-workspace.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ProjectWorkspace {
  private readonly router = inject(Router);
  private readonly playground = inject(PlaygroundService);
  private readonly jobs = inject(PlaygroundJobs);

  /** Id dalla rotta. */
  readonly id = input.required<string>();

  private readonly chat = viewChild(ChatPanel);

  protected readonly titleMaxLength = TITLE_MAX_LENGTH;

  protected readonly resource = httpResource<PlaygroundProject>(
    () => `/api/playground/projects/${encodeURIComponent(this.id())}`,
  );

  /**
   * Progetto corrente: quello caricato, poi sostituito dalle risposte delle azioni. Se un aggiornamento
   * periodico non riesce resta visibile l'ultimo stato noto (il controllo successivo riproverà).
   */
  protected readonly project = linkedSignal<PlaygroundProject | undefined, PlaygroundProject | undefined>({
    source: () => (this.resource.hasValue() ? this.resource.value() : undefined),
    computation: (value, previous) => value ?? (previous?.value?.id === this.id() ? previous.value : undefined),
  });

  protected readonly notFound = computed(() => {
    const error = this.resource.error();
    return error instanceof HttpErrorResponse && error.status === 404;
  });

  protected readonly busy = signal<BusyAction | null>(null);
  protected readonly errorMessage = signal<string | null>(null);
  protected readonly statusMessage = signal<string | null>(null);
  protected readonly confirmingBuild = signal(false);
  protected readonly confirmingRegenerate = signal(false);
  protected readonly confirmingDelete = signal(false);

  protected readonly isCompleted = computed(() => this.project()?.status === 'completed');
  protected readonly hasDraft = computed(() => !!this.project()?.draft);
  /**
   * Lavoro del portale sul progetto. La posizione in coda arriva da {@link PlaygroundJobs}, che la tiene
   * aggiornata: avanzare in coda non richiede di ricaricare il progetto.
   */
  protected readonly job = computed(() => {
    const job = this.project()?.job ?? null;
    const live = this.jobs.jobs().find((j) => j.projectId === this.id());
    return job && live && live.kind === job.kind && live.state === job.state
      ? { ...job, jobsAhead: live.jobsAhead }
      : job;
  });

  /** Il portale sta lavorando al progetto (in coda o in corso). */
  protected readonly jobActive = computed(() => isActiveJob(this.job()));
  private readonly activeKind = computed(() => (this.jobActive() ? this.job()!.kind : null));
  protected readonly isBuilding = computed(() => this.activeKind() === 'build');
  protected readonly replyPending = computed(() => this.activeKind() === 'reply');
  protected readonly draftPending = computed(() => this.activeKind() === 'draft');

  /**
   * Bozza o progetto completo non riusciti: le azioni sono "Riprova" e "Lascia perdere" nel riquadro
   * dell'errore; le azioni della bozza (che farebbero la stessa cosa) tornano dopo.
   */
  protected readonly draftJobFailed = computed(() => {
    const job = this.job();
    return job?.state === 'failed' && job.kind !== 'reply';
  });

  /** Cosa mostra la chat mentre il portale risponde. */
  protected readonly replyStatus = computed(() => {
    const job = this.job();
    if (!this.replyPending() || !job) return null;
    if (job.state === 'running') return 'Il portale sta scrivendo…';
    const ahead = job.jobsAhead ?? 0;
    return ahead === 0 ? 'Il portale ti risponde tra un attimo…' : `In coda: ${ahead} ${ahead === 1 ? 'richiesta' : 'richieste'} prima della tua…`;
  });

  /** Impostazioni applicate per ultime al modulo: evita di cancellare le modifiche a ogni aggiornamento. */
  private appliedSettings: string | null = null;
  /** Ultimo lavoro visto in corso: serve ad annunciarne la conclusione. */
  private lastActiveKind: JobKind | null = null;

  protected readonly chatPlaceholder = computed(() =>
    this.hasDraft() ? 'Chiedi una modifica alla bozza…' : 'Rispondi alle domande o aggiungi dettagli…',
  );

  // --- Impostazioni ---
  protected readonly settingsForm = inject(NonNullableFormBuilder).group({
    title: ['', [Validators.required, Validators.maxLength(TITLE_MAX_LENGTH)]],
    useOwnedPartsOnly: [false],
    highlightMissingParts: [false],
  });

  private readonly useOwnedPartsOnly = toSignal(this.settingsForm.controls.useOwnedPartsOnly.valueChanges, {
    initialValue: false,
  });

  protected readonly canChooseHighlight = computed(() => !this.useOwnedPartsOnly());

  constructor() {
    effect(() => {
      const project = this.project();
      if (project) this.resetSettings(project);
    });

    // Con un lavoro in corso il controllo dei lavori deve essere attivo (anche se avviato da un'altra scheda).
    effect(() => {
      if (this.jobActive()) untracked(() => void this.jobs.refresh());
    });

    // Il lavoro del progetto è cambiato (avanzamento in coda, conclusione, errore): si ricarica il progetto.
    let seenRevision: number | undefined;
    effect(() => {
      const revision = this.jobs.revision(this.id());
      if (seenRevision !== undefined && revision !== seenRevision) untracked(() => this.resource.reload());
      seenRevision = revision;
    });

    // Annuncia la conclusione del lavoro seguito mentre la pagina era aperta.
    effect(() => {
      const project = this.project();
      if (!project) return;
      const kind = this.activeKind();
      if (this.lastActiveKind && !kind && !project.job) {
        untracked(() => this.announceDone(this.lastActiveKind!, project));
      }
      this.lastActiveKind = kind;
    });
  }

  protected async send(content: string): Promise<void> {
    const ok = await this.run('message', (id) => this.playground.sendMessage(id, content));
    if (ok) this.chat()?.clear();
  }

  protected async generateDraft(): Promise<void> {
    await this.run('draft', (id) => this.playground.generateDraft(id));
  }

  protected async cancelJob(): Promise<void> {
    // Un lavoro annullato non va annunciato come concluso.
    this.lastActiveKind = null;
    await this.run('job', (id) => this.playground.cancelJob(id));
  }

  protected async retryJob(): Promise<void> {
    await this.run('job', (id) => this.playground.retryJob(id));
  }

  protected async generateBuild(): Promise<void> {
    this.confirmingBuild.set(false);
    await this.run('build', (id) => this.playground.generateBuild(id));
  }

  /** Nuovo progetto completo dalla stessa bozza: sostituirà quello attuale quando sarà pronto. */
  protected async regenerateBuild(): Promise<void> {
    this.confirmingRegenerate.set(false);
    await this.run('build', (id) => this.playground.generateBuild(id));
  }

  protected async saveSettings(): Promise<void> {
    if (this.settingsForm.invalid) {
      this.settingsForm.markAllAsTouched();
      return;
    }

    const { title, useOwnedPartsOnly, highlightMissingParts } = this.settingsForm.getRawValue();
    const request = {
      title: title.trim(),
      useOwnedPartsOnly,
      highlightMissingParts: useOwnedPartsOnly || highlightMissingParts,
    };
    if (await this.run('save', (id) => this.playground.update(id, request))) {
      this.statusMessage.set('Impostazioni salvate.');
    }
  }

  protected async delete(): Promise<void> {
    const project = this.project();
    if (!project) return;

    this.errorMessage.set(null);
    this.busy.set('delete');
    try {
      await this.playground.delete(project.id);
      await this.router.navigate(['/playground']);
    } catch (error) {
      this.errorMessage.set(toErrorMessage(error));
      this.confirmingDelete.set(false);
    } finally {
      this.busy.set(null);
    }
  }

  protected showTitleError(): boolean {
    const control = this.settingsForm.controls.title;
    return control.invalid && control.touched;
  }

  /** Esegue un'azione sul progetto e ne applica la risposta; restituisce `true` se è riuscita. */
  private async run(action: BusyAction, call: (id: string) => Promise<PlaygroundProject>): Promise<boolean> {
    const project = this.project();
    if (!project || this.busy()) return false;

    this.errorMessage.set(null);
    this.statusMessage.set(null);
    this.busy.set(action);
    try {
      this.project.set(await call(project.id));
      return true;
    } catch (error) {
      this.errorMessage.set(toErrorMessage(error));
      return false;
    } finally {
      this.busy.set(null);
    }
  }

  private announceDone(kind: JobKind, project: PlaygroundProject): void {
    if (kind === 'build' && project.status === 'completed') {
      this.statusMessage.set('Il progetto completo è pronto.');
      this.scrollToBuild();
    } else if (kind === 'draft' && project.draftVersion > 0) {
      this.statusMessage.set(`Bozza n. ${project.draftVersion} pronta.`);
    }
  }

  private scrollToBuild(): void {
    // Dopo il rendering della sezione del progetto.
    setTimeout(() =>
      document.getElementById('build-title')?.scrollIntoView?.({ behavior: 'smooth', block: 'start' }),
    );
  }

  private resetSettings(project: PlaygroundProject): void {
    const locked = project.status === 'completed' || this.isBuilding();
    const key = JSON.stringify([project.id, project.title, project.useOwnedPartsOnly, project.highlightMissingParts, locked]);
    if (key === this.appliedSettings) return;
    this.appliedSettings = key;

    this.settingsForm.reset({
      title: project.title,
      useOwnedPartsOnly: project.useOwnedPartsOnly,
      highlightMissingParts: project.highlightMissingParts,
    });
    // Il vincolo sui pezzi ha effetto sulla generazione: non si cambia durante né dopo.
    if (locked) {
      this.settingsForm.controls.useOwnedPartsOnly.disable();
    } else {
      this.settingsForm.controls.useOwnedPartsOnly.enable();
    }
  }
}
