import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

import { JobKind, JobSummary, ProjectStatus } from '../playground.models';
import { STATUS_LABELS } from '../project-filters';

const WORKING_LABELS: Record<JobKind, string> = {
  reply: 'Il portale risponde',
  draft: 'Bozza in arrivo',
  build: 'In generazione',
};

const FAILED_LABELS: Record<JobKind, string> = {
  reply: 'Risposta non riuscita',
  draft: 'Bozza non riuscita',
  build: 'Generazione non riuscita',
};

/**
 * Fase del progetto: in ideazione, bozza (con numero di versione) o completo. Mentre il portale lavora
 * al progetto in background (o se l'ultima richiesta non è riuscita) ne mostra lo stato.
 */
@Component({
  selector: 'bm-project-status-badge',
  template: `<span [class]="'badge status-' + kind()">{{ label() }}</span>`,
  styles: `
    .status-ideation {
      color: var(--bm-badge-unknown-text);
      background: var(--bm-badge-unknown-bg);
    }
    .status-draft {
      color: var(--bm-warning-text);
      background: var(--bm-warning-bg);
    }
    .status-working {
      color: var(--bm-info-text);
      background: var(--bm-info-bg);
    }
    .status-failed {
      color: var(--bm-danger-text);
      background: var(--bm-danger-bg);
    }
    .status-completed {
      color: var(--bm-badge-available-text);
      background: var(--bm-badge-available-bg);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ProjectStatusBadge {
  readonly status = input.required<ProjectStatus>();
  readonly draftVersion = input(0);
  readonly job = input<JobSummary | null>(null);

  protected readonly kind = computed(() => {
    const state = this.job()?.state;
    if (state === 'queued' || state === 'running') return 'working';
    return state === 'failed' ? 'failed' : this.status();
  });

  protected readonly label = computed(() => {
    const job = this.job();
    if (job && this.kind() === 'working') return WORKING_LABELS[job.kind];
    if (job && this.kind() === 'failed') return FAILED_LABELS[job.kind];
    const status = this.status();
    return status === 'draft' && this.draftVersion() > 1
      ? `${STATUS_LABELS.draft} v${this.draftVersion()}`
      : STATUS_LABELS[status];
  });
}
