import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';

import { SetsService } from './sets.service';
import { catalogSet, userSet } from './testing';

describe('SetsService', () => {
  let service: SetsService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(SetsService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('lookup: GET sul catalogo con numero ripulito e codificato', async () => {
    const promise = service.lookup('  a/b 1 ');

    const req = http.expectOne('/api/catalog/sets/a%2Fb%201');
    expect(req.request.method).toBe('GET');
    req.flush(catalogSet());

    expect((await promise).name).toBe('Millennium Falcon');
  });

  it('recognize: POST multipart con la foto', async () => {
    const image = new Blob([new Uint8Array([1, 2])], { type: 'image/jpeg' });
    const promise = service.recognize(image);

    const req = http.expectOne('/api/recognition/sets');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toBeInstanceOf(FormData);
    expect((req.request.body as FormData).get('image')).toBeInstanceOf(Blob);
    req.flush({ candidates: [], unmatched: [], description: null });

    expect((await promise).candidates).toEqual([]);
  });

  it('create: POST con il corpo della richiesta', async () => {
    const promise = service.create({ setNumber: '75192-1', quantity: 2, notes: null });

    const req = http.expectOne('/api/sets');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ setNumber: '75192-1', quantity: 2, notes: null });
    req.flush(userSet({ id: 'new' }), { status: 201, statusText: 'Created' });

    expect((await promise).id).toBe('new');
  });

  it('update: PUT sul set', async () => {
    const promise = service.update('a1', { quantity: 3, notes: 'x', refreshCatalog: true });

    const req = http.expectOne('/api/sets/a1');
    expect(req.request.method).toBe('PUT');
    expect(req.request.body).toEqual({ quantity: 3, notes: 'x', refreshCatalog: true });
    req.flush(userSet({ quantity: 3 }));

    expect((await promise).quantity).toBe(3);
  });

  it('delete: DELETE sul set', async () => {
    const promise = service.delete('a1');

    const req = http.expectOne('/api/sets/a1');
    expect(req.request.method).toBe('DELETE');
    req.flush(null, { status: 204, statusText: 'No Content' });

    await expect(promise).resolves.toBeNull();
  });

  it('propaga gli errori HTTP', async () => {
    const promise = service.lookup('99999');

    http.expectOne('/api/catalog/sets/99999').flush({ detail: 'non esiste' }, { status: 404, statusText: 'Not Found' });

    await expect(promise).rejects.toMatchObject({ status: 404 });
  });
});
