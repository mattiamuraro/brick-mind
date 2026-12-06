import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';

import { AuthService } from '../../../core/auth/auth.service';
import { Login } from './login';

describe('Login', () => {
  let fixture: ComponentFixture<Login>;
  let element: HTMLElement;
  let login: ReturnType<typeof vi.fn>;
  let navigateByUrl: ReturnType<typeof vi.spyOn>;

  beforeEach(async () => {
    login = vi.fn().mockResolvedValue({ id: '1', email: 'mario@example.com', displayName: 'Mario' });

    await TestBed.configureTestingModule({
      imports: [Login],
      providers: [provideRouter([]), { provide: AuthService, useValue: { login } }],
    }).compileComponents();

    navigateByUrl = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    fixture = TestBed.createComponent(Login);
    element = fixture.nativeElement;
    await fixture.whenStable();
  });

  const type = (selector: string, value: string) => {
    const input = element.querySelector<HTMLInputElement>(selector)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
  };

  const submit = async () => {
    element.querySelector('form')!.dispatchEvent(new Event('submit'));
    await fixture.whenStable();
  };

  it('mostra gli errori dei campi e non chiama l\'API se il form è vuoto', async () => {
    await submit();

    expect(login).not.toHaveBeenCalled();
    expect(element.querySelector('#email-error')?.textContent).toContain('email valido');
    expect(element.querySelector('#password-error')).not.toBeNull();
    expect(element.querySelector('#email')?.getAttribute('aria-invalid')).toBe('true');
  });

  it('effettua il login e naviga al returnUrl', async () => {
    fixture.componentRef.setInput('returnUrl', '/home?tab=1');
    type('#email', 'mario@example.com');
    type('#password', 'Password123');

    await submit();

    expect(login).toHaveBeenCalledWith({ email: 'mario@example.com', password: 'Password123', rememberMe: false });
    expect(navigateByUrl).toHaveBeenCalledWith('/home?tab=1');
  });

  it('ignora un returnUrl esterno e va alla home', async () => {
    fixture.componentRef.setInput('returnUrl', 'https://evil.com');
    type('#email', 'mario@example.com');
    type('#password', 'Password123');

    await submit();

    expect(navigateByUrl).toHaveBeenCalledWith('/home');
  });

  it('mostra il messaggio d\'errore dell\'API', async () => {
    login.mockRejectedValue(
      new HttpErrorResponse({ status: 401, error: { detail: 'Email o password non validi.' } }),
    );
    type('#email', 'mario@example.com');
    type('#password', 'Sbagliata1');

    await submit();

    expect(element.querySelector('[role="alert"]')?.textContent).toContain('Email o password non validi.');
    expect(navigateByUrl).not.toHaveBeenCalled();
  });

  it('mostra la conferma dopo la registrazione', async () => {
    fixture.componentRef.setInput('registered', 'true');
    await fixture.whenStable();

    expect(element.querySelector('[role="status"]')?.textContent).toContain('Registrazione completata');
  });
});
