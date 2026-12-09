import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';

import { BrowserNotifications } from '../../../core/notifications/browser-notifications';
import { JobKind, PlaygroundJob } from '../playground.models';

/** Ogni quanto aggiornare il tempo trascorso dalla richiesta. */
export const ELAPSED_REFRESH_MS = 30_000;

const WORKING: Record<JobKind, string> = {
  reply: 'Il portale sta scrivendo la risposta…',
  draft: 'Il portale sta preparando la bozza…',
  build: 'Generazione del progetto in corso…',
};

const QUEUED: Record<JobKind, string> = {
  reply: 'La risposta del portale è in coda…',
  draft: 'La bozza è in coda…',
  build: 'In coda per la generazione…',
};

const FAILED: Record<JobKind, string> = {
  reply: 'Il portale non è riuscito a rispondere',
  draft: 'La bozza non è stata generata',
  build: 'La generazione del progetto non è riuscita',
};

/**
 * Stato di un lavoro del portale in background: avanzamento (coda, tempo trascorso) con annullamento,
 * oppure l'errore con la possibilità di riprovare o lasciar perdere.
 */
@Component({
  selector: 'bm-job-status',
  template: `
    @let j = job();
    @if (j.state === 'failed') {
      <div class="alert alert-error job-failed" role="alert">
        <p>{{ failedTitle() }}{{ j.error ? ': ' + j.error : '.' }}</p>
        <div class="job-actions">
          <button type="button" class="btn btn-primary btn-inline" [disabled]="disabled()" (click)="retry.emit()">
            Riprova
          </button>
          <button type="button" class="btn btn-secondary" [disabled]="disabled()" (click)="cancel.emit()">
            Lascia perdere
          </button>
        </div>
      </div>
    } @else {
      <div class="job-progress" role="status">
        <span class="spinner" aria-hidden="true"></span>
        <div class="job-body">
          <p class="job-title">{{ title() }}</p>
          <p class="job-meta">
            @if (queueText(); as queue) {
              {{ queue }} ·
            }
            {{ elapsed() }}
          </p>
          @if (j.kind === 'build') {
            <p class="job-meta">
              Può richiedere qualche minuto. Puoi lasciare questa pagina: ti avviseremo quando il progetto è pronto.
            </p>
          }
          <div class="job-actions">
            <button type="button" class="btn btn-secondary" [disabled]="disabled()" (click)="cancel.emit()">
              Annulla
            </button>
            @if (notifications.canAsk()) {
              <button type="button" class="btn btn-secondary" (click)="notifications.requestPermission()">
                Avvisami con una notifica del sistema
              </button>
            }
          </div>
        </div>
      </div>
    }
  `,
  styles: `
    :host {
      display: block;
      margin: 1rem 0;
    }

    .job-progress {
      display: flex;
      gap: 0.75rem;
      align-items: flex-start;
      padding: 1rem;
      border: 1px solid var(--bm-border);
      border-radius: var(--bm-radius);
    }

    p {
      margin: 0;
    }

    .job-title {
      font-weight: 600;
    }

    .job-meta {
      margin-top: 0.25rem;
      color: var(--bm-text-muted);
      font-size: 0.875rem;
    }

    .job-actions {
      display: flex;
      flex-wrap: wrap;
      gap: 0.5rem;
      margin-top: 0.75rem;
    }

    .job-failed {
      margin: 0;
    }

    .spinner {
      flex: none;
      width: 1.25rem;
      height: 1.25rem;
      margin-top: 0.1rem;
      border: 3px solid var(--bm-border);
      border-top-color: currentColor;
      border-radius: 50%;
      animation: spin 1s linear infinite;
    }

    @keyframes spin {
      to {
        transform: rotate(360deg);
      }
    }

    @media (prefers-reduced-motion: reduce) {
      .spinner {
        animation: none;
      }
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class JobStatus {
  protected readonly notifications = inject(BrowserNotifications);

  readonly job = input.required<PlaygroundJob>();
  /** Un'azione sul progetto è in corso: i pulsanti sono disattivati. */
  readonly disabled = input(false);

  readonly cancel = output<void>();
  readonly retry = output<void>();

  private readonly now = signal(Date.now());

  protected readonly title = computed(() =>
    this.job().state === 'queued' ? QUEUED[this.job().kind] : WORKING[this.job().kind],
  );

  protected readonly failedTitle = computed(() => FAILED[this.job().kind]);

  protected readonly queueText = computed(() => {
    const { state, jobsAhead } = this.job();
    if (state !== 'queued' || jobsAhead === null) return null;
    if (jobsAhead === 0) return 'Sei il prossimo';
    return jobsAhead === 1 ? '1 richiesta prima della tua' : `${jobsAhead} richieste prima della tua`;
  });

  protected readonly elapsed = computed(() => {
    const minutes = Math.floor((this.now() - Date.parse(this.job().requestedAtUtc)) / 60_000);
    if (minutes < 1) return 'richiesta meno di un minuto fa';
    return minutes === 1 ? 'richiesta 1 minuto fa' : `richiesta ${minutes} minuti fa`;
  });

  constructor() {
    const timer = setInterval(() => this.now.set(Date.now()), ELAPSED_REFRESH_MS);
    inject(DestroyRef).onDestroy(() => clearInterval(timer));
  }
}
