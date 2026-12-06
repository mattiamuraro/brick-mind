import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, Router, RouterStateSnapshot, UrlTree, provideRouter } from '@angular/router';

import { authGuard, guestGuard } from './auth.guards';
import { AuthService } from './auth.service';

describe('auth guards', () => {
  let authenticated: boolean;
  let router: Router;

  beforeEach(() => {
    authenticated = false;
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: AuthService, useValue: { ensureSession: () => Promise.resolve(authenticated) } },
      ],
    });
    router = TestBed.inject(Router);
  });

  const run = (guard: typeof authGuard, url = '/home') =>
    TestBed.runInInjectionContext(() =>
      guard({} as ActivatedRouteSnapshot, { url } as RouterStateSnapshot),
    ) as Promise<boolean | UrlTree>;

  describe('authGuard', () => {
    it('consente l\'accesso se autenticato', async () => {
      authenticated = true;
      expect(await run(authGuard)).toBe(true);
    });

    it('reindirizza al login con returnUrl se non autenticato', async () => {
      const result = await run(authGuard, '/home?x=1');

      expect(result).toBeInstanceOf(UrlTree);
      expect(router.serializeUrl(result as UrlTree)).toBe('/login?returnUrl=%2Fhome%3Fx%3D1');
    });
  });

  describe('guestGuard', () => {
    it('consente l\'accesso se non autenticato', async () => {
      expect(await run(guestGuard)).toBe(true);
    });

    it('reindirizza alla home se già autenticato', async () => {
      authenticated = true;
      const result = await run(guestGuard);

      expect(router.serializeUrl(result as UrlTree)).toBe('/home');
    });
  });
});
