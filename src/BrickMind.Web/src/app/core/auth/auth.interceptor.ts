import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, throwError } from 'rxjs';

import { AuthService } from './auth.service';

/** Endpoint per cui un 401 è una risposta attesa e gestita dal chiamante. */
const IGNORED_URLS = ['/api/auth/login', '/api/auth/me'];

/**
 * Se una chiamata API restituisce 401 (sessione scaduta), azzera lo stato
 * di autenticazione e riporta l'utente alla pagina di login.
 */
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);
  const router = inject(Router);

  return next(req).pipe(
    catchError((error: unknown) => {
      const isIgnored = IGNORED_URLS.some((url) => req.url.startsWith(url));

      if (error instanceof HttpErrorResponse && error.status === 401 && !isIgnored) {
        auth.clearSession();
        void router.navigate(['/login'], { queryParams: { returnUrl: router.url } });
      }

      return throwError(() => error);
    }),
  );
};
