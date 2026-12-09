import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';

import { BrowserNotifications } from '../../../core/notifications/browser-notifications';
import { PlaygroundJob } from '../playground.models';
import { job } from '../testing';
import { JobStatus } from './job-status';

describe('JobStatus', () => {
  let fixture: ComponentFixture<JobStatus>;
  let element: HTMLElement;
  let canAsk: ReturnType<typeof signal<boolean>>;
  let requestPermission: ReturnType<typeof vi.fn>;

  const render = (value: PlaygroundJob) => {
    fixture.componentRef.setInput('job', value);
    fixture.detectChanges();
    return element;
  };

  const button = (text: string) =>
    Array.from(element.querySelectorAll('button')).find((b) => b.textContent?.includes(text));

  beforeEach(() => {
    canAsk = signal(false);
    requestPermission = vi.fn().mockResolvedValue(true);
    TestBed.configureTestingModule({
      providers: [{ provide: BrowserNotifications, useValue: { canAsk, requestPermission } }],
    });
    fixture = TestBed.createComponent(JobStatus);
    element = fixture.nativeElement;
  });

  it('in coda mostra quante richieste ci sono prima', () => {
    expect(render(job({ state: 'queued', jobsAhead: 2 })).textContent).toContain('2 richieste prima della tua');
    expect(render(job({ state: 'queued', jobsAhead: 1 })).textContent).toContain('1 richiesta prima della tua');
    expect(render(job({ state: 'queued', jobsAhead: 0 })).textContent).toContain('Sei il prossimo');
  });

  it('in corso mostra il lavoro e il tempo trascorso', () => {
    const text = render(job({ kind: 'reply' })).textContent!;

    expect(text).toContain('Il portale sta scrivendo la risposta');
    expect(text).toContain('richiesta 3 minuti fa');
    expect(text).not.toContain('ti avviseremo');
    expect(element.querySelector('[role="status"]')).not.toBeNull();
  });

  it('per il progetto completo invita a lasciare la pagina', () => {
    expect(render(job()).textContent).toContain('ti avviseremo quando il progetto è pronto');
  });

  it('annulla il lavoro in corso', () => {
    const cancel = vi.fn();
    fixture.componentInstance.cancel.subscribe(cancel);
    render(job());

    button('Annulla')!.click();

    expect(cancel).toHaveBeenCalledOnce();
  });

  it('se non è riuscito mostra il motivo, permette di riprovare o lasciar perdere', () => {
    const retry = vi.fn();
    const cancel = vi.fn();
    fixture.componentInstance.retry.subscribe(retry);
    fixture.componentInstance.cancel.subscribe(cancel);
    render(job({ kind: 'draft', state: 'failed', error: 'Il progettista non risponde.' }));

    expect(element.querySelector('[role="alert"]')?.textContent).toContain(
      'La bozza non è stata generata: Il progettista non risponde.',
    );
    button('Riprova')!.click();
    button('Lascia perdere')!.click();

    expect(retry).toHaveBeenCalledOnce();
    expect(cancel).toHaveBeenCalledOnce();
  });

  it('propone le notifiche del sistema solo se non sono ancora state chieste', () => {
    render(job());
    expect(button('notifica del sistema')).toBeUndefined();

    canAsk.set(true);
    fixture.detectChanges();
    button('notifica del sistema')!.click();

    expect(requestPermission).toHaveBeenCalledOnce();
  });

  it('con un\'azione in corso i pulsanti sono disattivati', () => {
    fixture.componentRef.setInput('disabled', true);
    render(job());

    expect(button('Annulla')!.disabled).toBe(true);
  });
});
