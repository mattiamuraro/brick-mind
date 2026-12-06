import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import { CurrentUser, LoginRequest, RegisterRequest } from './auth.models';

/**
 * Stato di autenticazione dell'utente. L'autenticazione è basata su un cookie HttpOnly
 * emesso dall'API: il frontend non gestisce token, conosce solo l'utente corrente.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);

  private readonly user = signal<CurrentUser | null>(null);
  private sessionChecked = false;

  readonly currentUser = this.user.asReadonly();
  readonly isAuthenticated = computed(() => this.user() !== null);

  /** Verifica (una sola volta) se esiste una sessione valida. */
  async ensureSession(): Promise<boolean> {
    if (!this.sessionChecked) {
      this.sessionChecked = true;
      try {
        this.user.set(await firstValueFrom(this.http.get<CurrentUser>('/api/auth/me')));
      } catch (error) {
        if (!(error instanceof HttpErrorResponse) || error.status !== 401) {
          // Errori diversi da 401: la sessione verrà riverificata al prossimo accesso.
          this.sessionChecked = false;
        }
        this.user.set(null);
      }
    }

    return this.isAuthenticated();
  }

  async login(request: LoginRequest): Promise<CurrentUser> {
    const user = await firstValueFrom(this.http.post<CurrentUser>('/api/auth/login', request));
    this.user.set(user);
    this.sessionChecked = true;
    return user;
  }

  async register(request: RegisterRequest): Promise<void> {
    await firstValueFrom(this.http.post('/api/auth/register', request));
  }

  async logout(): Promise<void> {
    try {
      await firstValueFrom(this.http.post('/api/auth/logout', null));
    } finally {
      this.clearSession();
    }
  }

  /** Dimentica l'utente corrente (es. cookie scaduto). */
  clearSession(): void {
    this.user.set(null);
    this.sessionChecked = true;
  }
}
