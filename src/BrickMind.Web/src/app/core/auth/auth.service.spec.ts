import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';

import { CurrentUser } from './auth.models';
import { AuthService } from './auth.service';

const USER: CurrentUser = { id: '1', email: 'mario@example.com', displayName: 'Mario' };

describe('AuthService', () => {
  let service: AuthService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    service = TestBed.inject(AuthService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('parte senza utente autenticato', () => {
    expect(service.isAuthenticated()).toBe(false);
    expect(service.currentUser()).toBeNull();
  });

  it('ensureSession carica l\'utente corrente se la sessione è valida', async () => {
    const result = service.ensureSession();
    http.expectOne('/api/auth/me').flush(USER);

    expect(await result).toBe(true);
    expect(service.currentUser()).toEqual(USER);
  });

  it('ensureSession con 401 lascia l\'utente non autenticato e non richiama l\'API', async () => {
    const first = service.ensureSession();
    http.expectOne('/api/auth/me').flush(null, { status: 401, statusText: 'Unauthorized' });

    expect(await first).toBe(false);
    expect(await service.ensureSession()).toBe(false);
    http.expectNone('/api/auth/me');
  });

  it('ensureSession riprova dopo un errore diverso da 401', async () => {
    const first = service.ensureSession();
    http.expectOne('/api/auth/me').flush(null, { status: 503, statusText: 'Unavailable' });
    expect(await first).toBe(false);

    const second = service.ensureSession();
    http.expectOne('/api/auth/me').flush(USER);
    expect(await second).toBe(true);
  });

  it('login invia le credenziali e memorizza l\'utente', async () => {
    const result = service.login({ email: USER.email, password: 'Password123', rememberMe: true });

    const req = http.expectOne('/api/auth/login');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ email: USER.email, password: 'Password123', rememberMe: true });
    req.flush(USER);

    expect(await result).toEqual(USER);
    expect(service.isAuthenticated()).toBe(true);
  });

  it('login fallito propaga l\'errore e resta non autenticato', async () => {
    const result = service.login({ email: USER.email, password: 'x', rememberMe: false });
    http.expectOne('/api/auth/login').flush({ detail: 'no' }, { status: 401, statusText: 'Unauthorized' });

    await expect(result).rejects.toBeTruthy();
    expect(service.isAuthenticated()).toBe(false);
  });

  it('register invia i dati di registrazione', async () => {
    const payload = { email: USER.email, password: 'Password123', displayName: 'Mario' };
    const result = service.register(payload);

    const req = http.expectOne('/api/auth/register');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual(payload);
    req.flush(USER, { status: 201, statusText: 'Created' });

    await expect(result).resolves.toBeUndefined();
  });

  it('logout azzera la sessione anche se l\'API fallisce', async () => {
    const login = service.login({ email: USER.email, password: 'Password123', rememberMe: false });
    http.expectOne('/api/auth/login').flush(USER);
    await login;

    const logout = service.logout();
    http.expectOne('/api/auth/logout').flush(null, { status: 500, statusText: 'Error' });

    await expect(logout).rejects.toBeTruthy();
    expect(service.isAuthenticated()).toBe(false);
  });
});
