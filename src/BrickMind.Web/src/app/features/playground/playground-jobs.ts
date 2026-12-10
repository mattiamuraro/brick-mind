import { DOCUMENT } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Subscription } from 'rxjs';

import { AuthService } from '../../core/auth/auth.service';
import { BrowserNotifications } from '../../core/notifications/browser-notifications';
import { Toasts } from '../../core/notifications/toasts';
import { JobKind, PlaygroundJobItem, PlaygroundJobList, isActiveJob } from './playground.models';

/** Attesa prima di riprovare dopo un errore (raddoppia a ogni errore, fino al massimo). */
export const JOB_RETRY_DELAY_MS = 2000;
export const JOB_MAX_RETRY_DELAY_MS = 30_000;

/** Segno davanti al titolo della scheda quando qualcosa è pronto mentre l'utente è altrove. */
export const TITLE_MARK = '● ';

/**
 * Lavori attivi visti per ultimi: al prossimo accesso si avvisa di quelli terminati nel frattempo.
 * Sono legati all'utente (su un computer condiviso un altro utente non ne vede i titoli) e vengono
 * cancellati alla fine della sessione.
 */
export const ACTIVE_JOBS_STORAGE_KEY = 'bm.playground.activeJobs';

interface TrackedJob {
  projectId: string;
  title: string;
  kind: JobKind;
}

interface StoredJobs {
  userId: string;
  jobs: TrackedJob[];
}

const DONE: Record<JobKind, (title: string) => string> = {
  reply: (title) => `Il portale ha risposto in «${title}».`,
  draft: (title) => `La bozza di «${title}» è pronta.`,
  build: (title) => `Il progetto completo «${title}» è pronto.`,
};

const FAILED: Record<JobKind, string> = {
  reply: 'La risposta del portale non è arrivata',
  draft: 'La bozza non è stata generata',
  build: 'La generazione del progetto non è riuscita',
};

/**
 * Segue i lavori del portale in background (risposte, bozze, progetti completi) da qualunque pagina.
 * Solo mentre ce n'è almeno uno attivo tiene aperta una richiesta a GET /api/playground/jobs?after=…,
 * a cui il server risponde appena qualcosa cambia: aggiornamenti immediati con pochissime richieste.
 * Quando un lavoro termina avvisa l'utente (avviso nell'app; con la scheda in secondo piano anche
 * notifica del sistema, se permessa, e un segno nel titolo della scheda).
 * Le pagine del Playground usano {@link revision} per ricaricarsi quando un lavoro cambia stato.
 */
@Injectable({ providedIn: 'root' })
export class PlaygroundJobs {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly toasts = inject(Toasts);
  private readonly notifications = inject(BrowserNotifications);
  private readonly auth = inject(AuthService);
  private readonly document = inject(DOCUMENT);
  private readonly storage = this.document.defaultView?.localStorage;

  private readonly items = signal<readonly PlaygroundJobItem[]>([]);
  private readonly revisions = signal<ReadonlyMap<string, number>>(new Map());
  private readonly changes = signal(0);

  /** Lavori in attesa, in corso o non riusciti dell'utente (con la posizione in coda aggiornata). */
  readonly jobs = this.items.asReadonly();
  readonly activeCount = computed(() => this.items().filter(isActiveJob).length);
  /** Cambia a ogni variazione di un qualunque lavoro (es. per ricaricare l'elenco dei progetti). */
  readonly version = this.changes.asReadonly();

  private started = false;
  private timer: ReturnType<typeof setTimeout> | undefined;
  private request: Subscription | undefined;
  private listVersion: string | null = null;
  private failures = 0;
  /** Ultimo stato noto di ogni lavoro (tipo e stato), per riconoscere le variazioni. */
  private known = new Map<string, string>();
  private readonly onVisible = () => {
    if (this.document.visibilityState === 'visible' && this.document.title.startsWith(TITLE_MARK)) {
      this.document.title = this.document.title.slice(TITLE_MARK.length);
    }
  };
  private tracked = new Map<string, TrackedJob>();

  /** Versione del lavoro del progetto: cambia quando il lavoro cambia stato o termina. */
  revision(projectId: string): number {
    return this.revisions().get(projectId) ?? 0;
  }

  /** Avvia il controllo (all'ingresso nell'area autenticata). */
  start(): void {
    if (this.started) return;
    this.started = true;
    this.tracked = this.readStoredJobs();
    this.document.addEventListener('visibilitychange', this.onVisible);
    this.refresh();
  }

  stop(): void {
    this.started = false;
    this.request?.unsubscribe();
    this.request = undefined;
    clearTimeout(this.timer);
    this.timer = undefined;
    this.document.removeEventListener('visibilitychange', this.onVisible);
    this.onVisible();
    this.listVersion = null;
    this.items.set([]);
    this.known.clear();
    this.tracked.clear();
    // Fine della sessione (logout o sessione scaduta): i titoli dei progetti non restano nel browser.
    this.removeStoredJobs();
  }

  /**
   * Aggiorna subito, ad esempio dopo aver chiesto un lavoro. Se una richiesta è già aperta non serve:
   * il server risponde da solo al cambiamento.
   */
  refresh(): void {
    if (!this.started || this.request) return;
    clearTimeout(this.timer);
    this.timer = undefined;
    this.load(null);
  }

  private load(after: string | null): void {
    const params: Record<string, string> = after ? { after } : {};
    this.request = this.http.get<PlaygroundJobList>('/api/playground/jobs', { params }).subscribe({
      next: (list) => {
        this.request = undefined;
        this.failures = 0;
        this.listVersion = list.version;
        this.apply(list.items);
        // Si resta in ascolto solo mentre c'è qualcosa da seguire.
        if (this.started && this.tracked.size > 0) this.load(this.listVersion);
      },
      error: () => {
        // Errore temporaneo (rete, API che si riavvia): si riprova con attese crescenti.
        this.request = undefined;
        this.failures++;
        const delay = Math.min(JOB_MAX_RETRY_DELAY_MS, JOB_RETRY_DELAY_MS * 2 ** (this.failures - 1));
        if (this.started) this.timer = setTimeout(() => this.load(this.listVersion), delay);
      },
    });
  }

  private apply(items: readonly PlaygroundJobItem[]): void {
    const byProject = new Map(items.map((job) => [job.projectId, job]));

    // Lavori seguiti che sono terminati (spariti dall'elenco) o non sono riusciti.
    for (const job of this.tracked.values()) {
      const current = byProject.get(job.projectId);
      if (!current) {
        this.announce(job, 'success', DONE[job.kind](job.title));
      } else if (current.state === 'failed') {
        this.announce(job, 'error', `${FAILED[job.kind]} per «${job.title}»: ${current.error ?? 'riprova.'}`);
      }
    }

    const next = new Map<string, string>();
    // La posizione in coda non conta: le pagine la leggono da `jobs` senza ricaricare il progetto.
    for (const job of items) next.set(job.projectId, `${job.kind}:${job.state}`);

    const changed = new Set<string>();
    for (const [id, key] of next) if (this.known.get(id) !== key) changed.add(id);
    for (const id of this.known.keys()) if (!next.has(id)) changed.add(id);

    this.known = next;
    this.tracked = new Map(
      items.filter(isActiveJob).map((job) => [job.projectId, { projectId: job.projectId, title: job.title, kind: job.kind }]),
    );
    this.storeJobs();
    this.items.set(items);

    if (changed.size > 0) {
      this.revisions.update((revisions) => {
        const updated = new Map(revisions);
        for (const id of changed) updated.set(id, (updated.get(id) ?? 0) + 1);
        return updated;
      });
      this.changes.update((v) => v + 1);
    }
  }

  private announce(job: TrackedJob, tone: 'success' | 'error', message: string): void {
    const commands = ['/playground', job.projectId];
    const hidden = this.notifications.isPageHidden();

    if (hidden) {
      if (this.notifications.enabled()) {
        this.notifications.show('BrickMind', message, () => void this.router.navigate(commands));
      }
      if (!this.document.title.startsWith(TITLE_MARK)) this.document.title = TITLE_MARK + this.document.title;
    }

    // Chi sta già guardando il progetto vede l'esito nella pagina: niente avviso doppio.
    const viewing = this.router.url.split(/[?#]/)[0] === `/playground/${job.projectId}`;
    if (!viewing || hidden) {
      this.toasts.show({ tone, message, link: { label: 'Apri il progetto', commands } });
    }
  }

  private readStoredJobs(): Map<string, TrackedJob> {
    try {
      const stored = JSON.parse(this.storage?.getItem(ACTIVE_JOBS_STORAGE_KEY) ?? 'null') as Partial<StoredJobs> | null;
      const userId = this.auth.currentUser()?.id;
      if (!stored || !userId || stored.userId !== userId) {
        // Di un altro utente (o in un formato precedente): non si mostrano.
        this.removeStoredJobs();
        return new Map();
      }

      return new Map(
        (Array.isArray(stored.jobs) ? stored.jobs : [])
          .filter((job) => typeof job?.projectId === 'string' && typeof job.title === 'string' && job.kind in DONE)
          .map((job) => [job.projectId, job]),
      );
    } catch {
      return new Map();
    }
  }

  private storeJobs(): void {
    const userId = this.auth.currentUser()?.id;
    if (this.tracked.size === 0 || !userId) {
      this.removeStoredJobs();
      return;
    }

    try {
      const stored: StoredJobs = { userId, jobs: [...this.tracked.values()] };
      this.storage?.setItem(ACTIVE_JOBS_STORAGE_KEY, JSON.stringify(stored));
    } catch {
      // Archiviazione non disponibile (navigazione privata): si avvisa solo durante la sessione.
    }
  }

  private removeStoredJobs(): void {
    try {
      this.storage?.removeItem(ACTIVE_JOBS_STORAGE_KEY);
    } catch {
      // Archiviazione non disponibile.
    }
  }
}
