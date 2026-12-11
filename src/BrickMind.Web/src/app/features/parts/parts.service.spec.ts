import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';

import { PartsService } from './parts.service';

describe('PartsService', () => {
  let service: PartsService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    service = TestBed.inject(PartsService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('invia la foto come multipart al riconoscimento dei pezzi', async () => {
    const image = new Blob(['x'], { type: 'image/jpeg' });
    const response = { candidates: [], searchText: null, colorName: null, description: null };

    const promise = service.recognize(image);
    const request = http.expectOne('/api/recognition/parts');
    request.flush(response);

    expect(request.request.method).toBe('POST');
    expect((request.request.body as FormData).get('image')).toBeInstanceOf(Blob);
    expect(await promise).toEqual(response);
  });

  it('imposta i pezzi sfusi di un colore', async () => {
    const promise = service.setLoose('3001', 4, 5);
    const request = http.expectOne('/api/parts/3001/colors/4/loose');
    request.flush({ partNumber: '3001', colorId: 4, quantity: 5 });

    expect(request.request.method).toBe('PUT');
    expect(request.request.body).toEqual({ quantity: 5 });
    await promise;
  });
});
