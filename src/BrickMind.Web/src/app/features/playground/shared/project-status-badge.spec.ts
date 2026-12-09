import { TestBed } from '@angular/core/testing';

import { JobSummary, ProjectStatus } from '../playground.models';
import { ProjectStatusBadge } from './project-status-badge';

describe('ProjectStatusBadge', () => {
  const render = (status: ProjectStatus, draftVersion = 0, job: JobSummary | null = null) => {
    const fixture = TestBed.createComponent(ProjectStatusBadge);
    fixture.componentRef.setInput('status', status);
    fixture.componentRef.setInput('draftVersion', draftVersion);
    fixture.componentRef.setInput('job', job);
    fixture.detectChanges();
    return fixture.nativeElement.querySelector('.badge') as HTMLElement;
  };

  it('mostra l\'etichetta della fase', () => {
    expect(render('ideation').textContent).toBe('In ideazione');
    expect(render('completed').textContent).toBe('Completo');
    expect(render('completed').className).toContain('status-completed');
  });

  it('per le bozze successive alla prima mostra la versione', () => {
    expect(render('draft', 1).textContent).toBe('Bozza');
    expect(render('draft', 3).textContent).toBe('Bozza v3');
  });

  it('mentre il portale lavora in background ne mostra lo stato', () => {
    expect(render('draft', 1, { kind: 'build', state: 'queued' }).textContent).toBe('In generazione');
    expect(render('draft', 1, { kind: 'build', state: 'running' }).className).toContain('status-working');
    expect(render('ideation', 0, { kind: 'reply', state: 'running' }).textContent).toBe('Il portale risponde');
    expect(render('ideation', 0, { kind: 'draft', state: 'queued' }).textContent).toBe('Bozza in arrivo');
  });

  it("se l'ultima richiesta non è riuscita lo segnala", () => {
    expect(render('draft', 2, { kind: 'build', state: 'failed' }).textContent).toBe('Generazione non riuscita');
    expect(render('ideation', 0, { kind: 'reply', state: 'failed' }).className).toContain('status-failed');
  });
});
