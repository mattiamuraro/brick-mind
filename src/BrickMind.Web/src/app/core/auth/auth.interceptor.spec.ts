import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { firstValueFrom } from 'rxjs';

import { authInterceptor } from './auth.interceptor';
import { AuthService } from './auth.service';

describe('authInterceptor', () => {
  let http: HttpClient;
  let controller: HttpTestingController;
  let clearSession: ReturnType<typeof vi.fn>;
  let navigate: ReturnType<typeof vi.spyOn>;

  beforeEach(() => {
    clearSession = vi.fn();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
        { provide: AuthService, useValue: { clearSession } },
      ],
    });
    http = TestBed.inject(HttpClient);
    controller = TestBed.inject(HttpTestingController);
    navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
  });

  afterEach(() => controller.verify());

  const request = (url: string, status: number) => {
    const result = firstValueFrom(http.get(url));
    controller.expectOne(url).flush(null, { status, statusText: 'x' });
    return result;
  };

  it('con 401 su un endpoint protetto azzera la sessione e va al login', async () => {
    await expect(request('/api/dashboard', 401)).rejects.toMatchObject({ status: 401 });

    expect(clearSession).toHaveBeenCalledOnce();
    expect(navigate).toHaveBeenCalledWith(['/login'], expect.objectContaining({ queryParams: expect.anything() }));
  });

  it.each(['/api/auth/login', '/api/auth/me'])('ignora il 401 atteso di %s', async (url) => {
    await expect(request(url, 401)).rejects.toMatchObject({ status: 401 });

    expect(clearSession).not.toHaveBeenCalled();
    expect(navigate).not.toHaveBeenCalled();
  });

  it('non interviene su errori diversi da 401', async () => {
    await expect(request('/api/dashboard', 500)).rejects.toMatchObject({ status: 500 });

    expect(clearSession).not.toHaveBeenCalled();
  });
});
