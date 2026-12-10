import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';

import { AuthService } from '../../core/auth/auth.service';
import { CurrentUser } from '../../core/auth/auth.models';
import { BrowserNotifications } from '../../core/notifications/browser-notifications';
import { Toasts } from '../../core/notifications/toasts';
import { ACTIVE_JOBS_STORAGE_KEY, JOB_RETRY_DELAY_MS, PlaygroundJobs, TITLE_MARK } from './playground-jobs';
import { PlaygroundJobItem } from './playground.models';

@Component({ template: '' })
class Blank {}

describe('PlaygroundJobs', () => {
  let jobs: PlaygroundJobs;
  let http: HttpTestingController;
  let toasts: Toasts;
  const currentUser = signal<CurrentUser | null>({ id: 'u1', email: 'mario@example.com', displayName: 'Mario' });

  const store = (userId: string, jobs = [{ projectId: 'p1', title: 'Faro', kind: 'build' }]) =>
    localStorage.setItem(ACTIVE_JOBS_STORAGE_KEY, JSON.stringify({ userId, jobs }));
  let notifications: {
    enabled: ReturnType<typeof signal<boolean>>;
    isPageHidden: ReturnType<typeof vi.fn>;
    show: ReturnType<typeof vi.fn>;
  };

  const item = (overrides: Partial<PlaygroundJobItem> = {}): PlaygroundJobItem => ({
    projectId: 'p1',
    title: 'Faro',
    kind: 'build',
    state: 'running',
    error: null,
    requestedAtUtc: '2026-12-08T10:00:00Z',
    jobsAhead: null,
    ...overrides,
  });

  /** La richiesta aperta verso l'elenco dei lavori. */
  const pending = (): TestRequest => http.expectOne((req) => req.url === '/api/playground/jobs');

  const respond = (items: PlaygroundJobItem[], version = `v${Math.random()}`) => {
    const request = pending();
    request.flush({ items, version });
    return request;
  };

  beforeEach(() => {
    localStorage.removeItem(ACTIVE_JOBS_STORAGE_KEY);
    document.title = 'Playground · BrickMind';
    notifications = { enabled: signal(false), isPageHidden: vi.fn().mockReturnValue(false), show: vi.fn() };
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: '**', component: Blank }]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: BrowserNotifications, useValue: notifications },
        { provide: AuthService, useValue: { currentUser } },
      ],
    });
    jobs = TestBed.inject(PlaygroundJobs);
    http = TestBed.inject(HttpTestingController);
    toasts = TestBed.inject(Toasts);
  });

  afterEach(() => {
    jobs.stop();
    http.verify();
    vi.useRealTimers();
  });

  it('resta in ascolto dei cambiamenti finché ci sono lavori attivi', () => {
    jobs.start();
    const first = respond([item()], 'v1');
    expect(first.request.params.has('after')).toBe(false);
    expect(jobs.activeCount()).toBe(1);
    expect(jobs.revision('p1')).toBe(1);

    // Il server risponde solo quando qualcosa cambia: la nuova richiesta dichiara cosa si conosce già.
    const next = respond([], 'v2');
    expect(next.request.params.get('after')).toBe('v1');

    expect(jobs.activeCount()).toBe(0);
    expect(jobs.revision('p1')).toBe(2);
    expect(toasts.toasts()).toEqual([
      expect.objectContaining({
        tone: 'success',
        message: 'Il progetto completo «Faro» è pronto.',
        link: { label: 'Apri il progetto', commands: ['/playground', 'p1'] },
      }),
    ]);
    http.expectNone('/api/playground/jobs');
  });

  it('senza lavori attivi non tiene richieste aperte; refresh riprende ad ascoltare', () => {
    jobs.start();
    respond([]);
    http.expectNone((req) => req.url === '/api/playground/jobs');

    jobs.refresh();
    respond([item()]);
    jobs.refresh(); // già in ascolto: nessuna richiesta in più
    expect(pending().request.params.has('after')).toBe(true);
  });

  it('la posizione in coda si aggiorna senza segnalare un cambiamento del progetto', () => {
    jobs.start();
    respond([item({ state: 'queued', jobsAhead: 2 })]);
    respond([item({ state: 'queued', jobsAhead: 1 })]);

    expect(jobs.jobs()[0].jobsAhead).toBe(1);
    expect(jobs.revision('p1')).toBe(1);
    pending().flush({ items: [], version: 'fine' });
  });

  it('avvisa anche delle risposte e degli errori', () => {
    jobs.start();
    respond([item({ kind: 'reply' }), item({ projectId: 'p2', title: 'Treno', kind: 'draft' })]);

    respond([item({ projectId: 'p2', title: 'Treno', kind: 'draft', state: 'failed', error: 'Il progettista non risponde.' })]);

    expect(toasts.toasts().map((t) => [t.tone, t.message])).toEqual([
      ['success', 'Il portale ha risposto in «Faro».'],
      ['error', 'La bozza non è stata generata per «Treno»: Il progettista non risponde.'],
    ]);
  });

  it('chi sta guardando il progetto non riceve un avviso doppio', async () => {
    await TestBed.inject(Router).navigateByUrl('/playground/p1');
    jobs.start();
    respond([item()]);

    respond([]);

    expect(toasts.toasts()).toEqual([]);
    expect(jobs.revision('p1')).toBe(2);
  });

  it('con la scheda in secondo piano usa la notifica del sistema e segna il titolo', () => {
    notifications.enabled.set(true);
    notifications.isPageHidden.mockReturnValue(true);
    jobs.start();
    respond([item()]);

    respond([]);

    expect(notifications.show).toHaveBeenCalledWith('BrickMind', 'Il progetto completo «Faro» è pronto.', expect.any(Function));
    expect(document.title).toBe(TITLE_MARK + 'Playground · BrickMind');

    Object.defineProperty(document, 'visibilityState', { value: 'visible', configurable: true });
    document.dispatchEvent(new Event('visibilitychange'));
    expect(document.title).toBe('Playground · BrickMind');
  });

  it('i lavori già falliti non vengono annunciati di nuovo', () => {
    jobs.start();
    respond([item({ state: 'failed', error: 'x' })]);
    jobs.refresh();
    respond([item({ state: 'failed', error: 'x' })]);

    expect(toasts.toasts()).toEqual([]);
    expect(jobs.revision('p1')).toBe(1);
  });

  it("al rientro avvisa dei lavori terminati mentre l'app era chiusa", () => {
    store('u1');
    jobs.start();

    respond([]);

    expect(toasts.toasts()[0].message).toBe('Il progetto completo «Faro» è pronto.');
    expect(localStorage.getItem(ACTIVE_JOBS_STORAGE_KEY)).toBeNull();
  });

  it("i lavori salvati da un altro utente non vengono mostrati e sono cancellati", () => {
    store('altro-utente');
    jobs.start();

    respond([]);

    expect(toasts.toasts()).toEqual([]);
    expect(localStorage.getItem(ACTIVE_JOBS_STORAGE_KEY)).toBeNull();
  });

  it("salva i lavori attivi insieme all'utente", () => {
    jobs.start();
    respond([item()]);

    expect(JSON.parse(localStorage.getItem(ACTIVE_JOBS_STORAGE_KEY)!)).toEqual({
      userId: 'u1',
      jobs: [{ projectId: 'p1', title: 'Faro', kind: 'build' }],
    });
    pending(); // il controllo resta in ascolto
  });

  it('alla fine della sessione cancella i lavori salvati', () => {
    jobs.start();
    respond([item()]);
    pending();

    jobs.stop();

    expect(localStorage.getItem(ACTIVE_JOBS_STORAGE_KEY)).toBeNull();
  });

  it('dopo un errore di rete riprova con attese crescenti', () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });
    jobs.start();
    respond([item()], 'v1');

    pending().flush(null, { status: 502, statusText: 'Bad Gateway' });
    vi.advanceTimersByTime(JOB_RETRY_DELAY_MS - 1);
    http.expectNone((req) => req.url === '/api/playground/jobs');
    vi.advanceTimersByTime(1);
    pending().flush(null, { status: 502, statusText: 'Bad Gateway' });
    vi.advanceTimersByTime(JOB_RETRY_DELAY_MS);
    http.expectNone((req) => req.url === '/api/playground/jobs');
    vi.advanceTimersByTime(JOB_RETRY_DELAY_MS);

    const retried = pending();
    expect(retried.request.params.get('after')).toBe('v1');
    expect(jobs.activeCount()).toBe(1);
    expect(toasts.toasts()).toEqual([]);
    retried.flush({ items: [], version: 'v2' });
  });

  it('stop chiude la richiesta aperta', () => {
    jobs.start();
    respond([item()]);
    const open = pending();

    jobs.stop();

    expect(open.cancelled).toBe(true);
  });
});
