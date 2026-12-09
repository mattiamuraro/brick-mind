import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';

import { PlaygroundService } from './playground.service';
import { completedProject, draftProject, project } from './testing';

describe('PlaygroundService', () => {
  let service: PlaygroundService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(PlaygroundService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('create: POST con idea e opzioni sui pezzi', async () => {
    const request = { idea: 'Un faro', useOwnedPartsOnly: true, highlightMissingParts: true };
    const promise = service.create(request);

    const req = http.expectOne('/api/playground/projects');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual(request);
    req.flush(project());

    expect((await promise).id).toBe('p1');
  });

  it('sendMessage: POST del testo sui messaggi del progetto', async () => {
    const promise = service.sendMessage('p1', 'Più alto');

    const req = http.expectOne('/api/playground/projects/p1/messages');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ content: 'Più alto' });
    req.flush(project());

    await promise;
  });

  it('generateDraft e generateBuild: POST senza corpo', async () => {
    const draft = service.generateDraft('p1');
    const draftReq = http.expectOne('/api/playground/projects/p1/draft');
    expect(draftReq.request.method).toBe('POST');
    draftReq.flush(draftProject());
    expect((await draft).status).toBe('draft');

    const build = service.generateBuild('p1');
    const buildReq = http.expectOne('/api/playground/projects/p1/build');
    expect(buildReq.request.method).toBe('POST');
    buildReq.flush(completedProject());
    expect((await build).status).toBe('completed');
  });

  it('update: PUT di titolo e opzioni', async () => {
    const request = { title: 'Faro', useOwnedPartsOnly: false, highlightMissingParts: true };
    const promise = service.update('p1', request);

    const req = http.expectOne('/api/playground/projects/p1');
    expect(req.request.method).toBe('PUT');
    expect(req.request.body).toEqual(request);
    req.flush(project());

    await promise;
  });

  it('delete: DELETE del progetto', async () => {
    const promise = service.delete('p1');

    const req = http.expectOne('/api/playground/projects/p1');
    expect(req.request.method).toBe('DELETE');
    req.flush(null, { status: 204, statusText: 'No Content' });

    await promise;
  });
});
