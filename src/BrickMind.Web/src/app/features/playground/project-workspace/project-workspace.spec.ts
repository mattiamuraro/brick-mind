import { registerLocaleData } from '@angular/common';
import { HttpErrorResponse, provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import localeIt from '@angular/common/locales/it';
import { LOCALE_ID } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';

import { PlaygroundProject } from '../playground.models';
import { PlaygroundService } from '../playground.service';
import { PlaygroundJobs } from '../playground-jobs';
import {
  buildWithAvailability,
  completedProject,
  draftProject,
  fakePlaygroundJobs,
  job,
  project,
} from '../testing';
import { ProjectWorkspace } from './project-workspace';

type ServiceMock = { [K in keyof PlaygroundService]: ReturnType<typeof vi.fn> };

describe('ProjectWorkspace', () => {
  let fixture: ComponentFixture<ProjectWorkspace>;
  let element: HTMLElement;
  let http: HttpTestingController;
  let navigate: ReturnType<typeof vi.spyOn>;
  let service: ServiceMock;
  let jobs: ReturnType<typeof fakePlaygroundJobs>;

  beforeEach(() => {
    registerLocaleData(localeIt);
    jobs = fakePlaygroundJobs();
    service = {
      create: vi.fn(),
      sendMessage: vi.fn(),
      generateDraft: vi.fn(),
      generateBuild: vi.fn(),
      cancelJob: vi.fn(),
      retryJob: vi.fn(),
      update: vi.fn(),
      delete: vi.fn().mockResolvedValue(undefined),
    };

    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: LOCALE_ID, useValue: 'it' },
        { provide: PlaygroundService, useValue: service },
        { provide: PlaygroundJobs, useValue: jobs },
      ],
    });
    navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(ProjectWorkspace);
    element = fixture.nativeElement;
    fixture.componentRef.setInput('id', 'p1');
  });

  afterEach(() => http.verify());

  const load = async (value: PlaygroundProject) => {
    fixture.detectChanges();
    http.expectOne('/api/playground/projects/p1').flush(value);
    await fixture.whenStable();
  };

  const button = (text: string) =>
    Array.from(element.querySelectorAll<HTMLButtonElement>('button')).find((b) => b.textContent?.includes(text));

  const typeMessage = (value: string) => {
    const textarea = element.querySelector<HTMLTextAreaElement>('#chat-input')!;
    textarea.value = value;
    textarea.dispatchEvent(new Event('input'));
  };

  const sendMessage = async (value: string) => {
    typeMessage(value);
    element.querySelector<HTMLFormElement>('.chat-form')!.dispatchEvent(new Event('submit'));
    await fixture.whenStable();
  };

  it('in ideazione mostra conversazione, stato e invito a generare la bozza', async () => {
    await load(project());

    expect(element.querySelector('h1')?.textContent).toBe('Faro sulla scogliera');
    expect(element.querySelector('.badge')?.textContent).toBe('In ideazione');
    expect(element.querySelectorAll('[role="log"] li').length).toBe(2);
    expect(button('Genera bozza')?.className).toContain('btn-secondary');
    expect(button('Genera il progetto completo')).toBeUndefined();
  });

  it('quando il portale è pronto la generazione della bozza è l\'azione principale', async () => {
    await load(project({ isReadyForDraft: true }));

    expect(element.querySelector('.ready')?.textContent).toContain('abbastanza informazioni');
    expect(button('Genera bozza')?.className).toContain('btn-primary');
  });

  it('invia un messaggio, mostra la risposta e svuota il campo', async () => {
    await load(project());
    const answered = project({
      isReadyForDraft: true,
      messages: [
        ...project().messages,
        { id: 'm3', role: 'user', content: 'Alto 30 cm', createdAtUtc: '2026-12-07T10:01:00Z' },
        { id: 'm4', role: 'assistant', content: 'Posso generare la bozza.', createdAtUtc: '2026-12-07T10:01:05Z' },
      ],
    });
    service.sendMessage.mockResolvedValue(answered);

    await sendMessage('Alto 30 cm');

    expect(service.sendMessage).toHaveBeenCalledWith('p1', 'Alto 30 cm');
    expect(element.querySelectorAll('[role="log"] li').length).toBe(4);
    expect(element.querySelector<HTMLTextAreaElement>('#chat-input')!.value).toBe('');
  });

  it('se il messaggio non viene accettato mostra l\'errore e conserva il testo', async () => {
    await load(project());
    service.sendMessage.mockRejectedValue(
      new HttpErrorResponse({ status: 503, error: { detail: 'Il progettista non risponde.' } }),
    );

    await sendMessage('Alto 30 cm');

    expect(element.querySelector('[role="alert"]')?.textContent).toContain('Il progettista non risponde.');
    expect(element.querySelector<HTMLTextAreaElement>('#chat-input')!.value).toBe('Alto 30 cm');
  });

  it("in ideazione, finché l'idea è vaga, annuncia l'anteprima", async () => {
    await load(project());

    expect(element.querySelector('bm-build-preview')).toBeNull();
    expect(element.querySelector('.preview-placeholder')?.textContent).toContain('anteprima');
  });

  it("mostra l'anteprima già durante la conversazione e la segnala in aggiornamento", async () => {
    await load(project({ previewVersion: 2 }));
    let reply!: (value: PlaygroundProject) => void;
    service.sendMessage.mockReturnValue(new Promise<PlaygroundProject>((resolve) => (reply = resolve)));

    const image = element.querySelector<HTMLImageElement>('bm-build-preview img')!;
    expect(image.getAttribute('src')).toBe('/api/playground/projects/p1/preview/image?v=2');
    expect(element.querySelector('.preview-placeholder')).toBeNull();

    typeMessage('Più alto');
    element.querySelector<HTMLFormElement>('.chat-form')!.dispatchEvent(new Event('submit'));
    fixture.detectChanges();
    expect(element.querySelector('bm-build-preview figure')!.getAttribute('aria-busy')).toBe('true');

    reply(project({ previewVersion: 3 }));
    await Promise.resolve();
    await fixture.whenStable();

    expect(element.querySelector('bm-build-preview img')!.getAttribute('src')).toBe(
      '/api/playground/projects/p1/preview/image?v=3',
    );
  });

  it('la bozza è accompagnata dalla sua anteprima', async () => {
    await load(draftProject());

    expect(element.querySelector('bm-build-preview img')!.getAttribute('alt')).toBe(
      'Anteprima di Faro sulla scogliera',
    );
  });

  it('chiede conferma prima di generare il progetto completo', async () => {
    await load(draftProject());
    service.generateBuild.mockResolvedValue(completedProject());

    button('Genera il progetto completo')!.click();
    await fixture.whenStable();
    expect(element.textContent).toContain('non sarà più modificabile');
    expect(service.generateBuild).not.toHaveBeenCalled();

    button('Sì, genera')!.click();
    await fixture.whenStable();

    expect(service.generateBuild).toHaveBeenCalledWith('p1');
    expect(element.querySelector('#build-title')).not.toBeNull();
    expect(element.querySelector('bm-build-view')).not.toBeNull();
    expect(element.querySelector('.chat-form')).toBeNull();
    expect(element.querySelector('details.conversation')).not.toBeNull();
  });

  it('avvia la generazione in background e ne mostra lo stato', async () => {
    await load(draftProject());
    service.generateBuild.mockResolvedValue(draftProject({ job: job({ state: 'queued', jobsAhead: 2 }) }));

    button('Genera il progetto completo')!.click();
    await fixture.whenStable();
    button('Sì, genera')!.click();
    await fixture.whenStable();

    expect(element.querySelector('.badge')?.textContent).toBe('In generazione');
    const status = element.querySelector('.draft-panel bm-job-status')!;
    expect(status.textContent).toContain('In coda per la generazione');
    expect(status.textContent).toContain('2 richieste prima della tua');
    expect(status.textContent).toContain('ti avviseremo');
    expect(button('Genera il progetto completo')).toBeUndefined();
    expect(element.querySelector<HTMLInputElement>('input[formcontrolname="useOwnedPartsOnly"]')!.disabled).toBe(true);
    expect(jobs.refreshCalls).toBeGreaterThan(0);
  });

  it('quando il lavoro cambia ricarica il progetto e annuncia che è pronto', async () => {
    await load(draftProject({ job: job() }));
    expect(element.querySelector('bm-job-status')?.textContent).toContain('Generazione del progetto in corso');

    jobs.bump('p1');
    TestBed.tick();
    http.expectOne('/api/playground/projects/p1').flush(completedProject());
    await fixture.whenStable();

    expect(element.querySelector('bm-job-status')).toBeNull();
    expect(element.querySelector('bm-build-view')).not.toBeNull();
    expect(element.querySelector('.alert-success')?.textContent).toContain('Il progetto completo è pronto');
  });

  it('se il ricaricamento non riesce resta visibile lo stato del lavoro', async () => {
    await load(draftProject({ job: job() }));

    jobs.bump('p1');
    TestBed.tick();
    http.expectOne('/api/playground/projects/p1').flush(null, { status: 502, statusText: 'Bad Gateway' });
    await fixture.whenStable();

    expect(element.querySelector('bm-job-status')).not.toBeNull();
    expect(element.querySelector('h1')?.textContent).toBe('Faro sulla scogliera');
  });

  it('se la generazione non riesce mostra il motivo e permette di riprovare', async () => {
    await load(draftProject({ job: job({ state: 'failed', error: 'Il motore di costruzione non risponde.' }) }));
    service.retryJob.mockResolvedValue(draftProject({ job: job({ state: 'queued', jobsAhead: 0 }) }));

    expect(element.querySelector('[role="alert"]')?.textContent).toContain('Il motore di costruzione non risponde.');
    expect(element.querySelector('.badge')?.textContent).toBe('Generazione non riuscita');
    expect(button('Genera il progetto completo')).toBeUndefined(); // "Riprova" fa già la stessa cosa

    button('Riprova')!.click();
    await fixture.whenStable();

    expect(service.retryJob).toHaveBeenCalledWith('p1');
    expect(element.querySelector('bm-job-status')?.textContent).toContain('Sei il prossimo');
  });

  it('richiede la bozza e la annuncia quando arriva', async () => {
    await load(project({ isReadyForDraft: true }));
    service.generateDraft.mockResolvedValue(project({ isReadyForDraft: true, job: job({ kind: 'draft', state: 'queued' }) }));

    button('Genera bozza')!.click();
    await fixture.whenStable();
    expect(element.querySelector('.draft-panel bm-job-status')?.textContent).toContain('La bozza è in coda');
    expect(button('Genera bozza')).toBeUndefined();

    jobs.bump('p1');
    TestBed.tick();
    http.expectOne('/api/playground/projects/p1').flush(draftProject());
    await fixture.whenStable();

    expect(element.querySelector('bm-draft-card h3')?.textContent).toBe('Faro sulla scogliera');
    expect(element.querySelector('.alert-success')?.textContent).toContain('Bozza n. 1 pronta');
  });

  it('mentre il portale risponde si può già scrivere; Interrompi annulla la risposta', async () => {
    await load(project({ canSendMessages: false, job: job({ kind: 'reply' }) }));
    service.cancelJob.mockResolvedValue(project());

    expect(element.querySelector('.message-typing')?.textContent).toContain('Il portale sta scrivendo');
    expect(element.querySelector('bm-job-status')).toBeNull();
    expect(element.querySelector('#chat-input')).not.toBeNull();
    expect(button('Invia')).toBeUndefined();

    button('Interrompi')!.click();
    await fixture.whenStable();

    expect(service.cancelJob).toHaveBeenCalledWith('p1');
    expect(element.querySelector('.message-typing')).toBeNull();
    expect(element.querySelector('.alert-success')).toBeNull();
    expect(button('Invia')).not.toBeUndefined();
  });

  it('la posizione in coda si aggiorna senza ricaricare il progetto', async () => {
    await load(project({ canSendMessages: false, job: job({ kind: 'reply', state: 'queued', jobsAhead: 2 }) }));
    expect(element.querySelector('.message-typing')?.textContent).toContain('2 richieste prima della tua');

    jobs.jobs.set([{ ...job({ kind: 'reply', state: 'queued', jobsAhead: 0 }), projectId: 'p1', title: 'Faro' }]);
    await fixture.whenStable();

    expect(element.querySelector('.message-typing')?.textContent).toContain('tra un attimo');
  });

  it('se la risposta non arriva propone di riprovare', async () => {
    await load(project({ job: job({ kind: 'reply', state: 'failed', error: 'Il progettista non risponde.' }) }));

    expect(element.querySelector('.conversation [role="alert"]')?.textContent).toContain('Il progettista non risponde.');
    expect(button('Riprova')).not.toBeUndefined();
  });

  it('progetto completo: il vincolo sui pezzi non si può più cambiare, l\'evidenziazione sì', async () => {
    await load(completedProject({ build: buildWithAvailability(), highlightMissingParts: true }));

    const owned = element.querySelector<HTMLInputElement>('input[formcontrolname="useOwnedPartsOnly"]')!;
    expect(owned.disabled).toBe(true);
    expect(element.querySelector('#owned-hint')?.textContent).toContain('non si può più cambiare');
    expect(element.querySelector('.parts-table tr.missing')).not.toBeNull();
  });

  it('progetto completo: si può rigenerare dopo conferma, tenendo visibile quello attuale', async () => {
    await load(completedProject());
    service.generateBuild.mockResolvedValue(completedProject({ job: job({ state: 'queued', jobsAhead: 0 }) }));

    button('Rigenera il progetto')!.click();
    await fixture.whenStable();
    expect(element.textContent).toContain('sostituirà quello attuale');
    expect(service.generateBuild).not.toHaveBeenCalled();

    button('Sì, rigenera')!.click();
    await fixture.whenStable();

    expect(service.generateBuild).toHaveBeenCalledWith('p1');
    expect(element.querySelector('bm-build-view')).not.toBeNull();
    expect(element.querySelector('bm-job-status')?.textContent).toContain('Sei il prossimo');
    expect(element.textContent).toContain('resta disponibile finché quello nuovo non è pronto');
    expect(button('Rigenera il progetto')).toBeUndefined();
  });

  it('progetto completo: se la rigenerazione non riesce si può riprovare o lasciar perdere', async () => {
    await load(completedProject({ job: job({ state: 'failed', error: 'Il progettista ha impiegato troppo tempo.' }) }));
    service.cancelJob.mockResolvedValue(completedProject());

    expect(element.querySelector('[role="alert"]')?.textContent).toContain('impiegato troppo tempo');
    expect(element.querySelector('bm-build-view')).not.toBeNull();
    expect(button('Riprova')).not.toBeUndefined();

    button('Lascia perdere')!.click();
    await fixture.whenStable();

    expect(service.cancelJob).toHaveBeenCalledWith('p1');
    expect(button('Rigenera il progetto')).not.toBeUndefined();
  });

  it('salva titolo e opzioni sui pezzi', async () => {
    await load(project());
    service.update.mockResolvedValue(project({ title: 'Faro del porto', useOwnedPartsOnly: true, highlightMissingParts: true }));

    const title = element.querySelector<HTMLInputElement>('#project-title')!;
    title.value = ' Faro del porto ';
    title.dispatchEvent(new Event('input'));
    element.querySelector<HTMLInputElement>('input[formcontrolname="useOwnedPartsOnly"]')!.click();
    await fixture.whenStable();

    expect(element.querySelector('input[formcontrolname="highlightMissingParts"]')).toBeNull();

    button('Salva')!.click();
    await fixture.whenStable();

    expect(service.update).toHaveBeenCalledWith('p1', {
      title: 'Faro del porto',
      useOwnedPartsOnly: true,
      highlightMissingParts: true,
    });
    expect(element.querySelector('h1')?.textContent).toBe('Faro del porto');
    expect(element.querySelector('.alert-success')?.textContent).toContain('Impostazioni salvate');
  });

  it('elimina il progetto dopo conferma e torna all\'elenco', async () => {
    await load(project());

    button('Elimina progetto')!.click();
    await fixture.whenStable();
    button('Elimina')!.click();
    await fixture.whenStable();

    expect(service.delete).toHaveBeenCalledWith('p1');
    expect(navigate).toHaveBeenCalledWith(['/playground']);
  });

  it('progetto inesistente', async () => {
    fixture.detectChanges();
    http.expectOne('/api/playground/projects/p1').flush(null, { status: 404, statusText: 'Not Found' });
    await fixture.whenStable();

    expect(element.querySelector('[role="alert"]')?.textContent).toContain('Progetto non trovato');
  });
});
