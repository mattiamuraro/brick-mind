import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';

import { AuthService } from '../../../core/auth/auth.service';
import { PASSWORD_PATTERN, Register } from './register';

describe('Register', () => {
  let fixture: ComponentFixture<Register>;
  let element: HTMLElement;
  let register: ReturnType<typeof vi.fn>;
  let navigate: ReturnType<typeof vi.spyOn>;

  beforeEach(async () => {
    register = vi.fn().mockResolvedValue(undefined);

    await TestBed.configureTestingModule({
      imports: [Register],
      providers: [provideRouter([]), { provide: AuthService, useValue: { register } }],
    }).compileComponents();

    navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    fixture = TestBed.createComponent(Register);
    element = fixture.nativeElement;
    await fixture.whenStable();
  });

  const type = (selector: string, value: string) => {
    const input = element.querySelector<HTMLInputElement>(selector)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
  };

  const fill = (password = 'Password123') => {
    type('#displayName', 'Mario');
    type('#email', 'mario@example.com');
    type('#password', password);
  };

  const submit = async () => {
    element.querySelector('form')!.dispatchEvent(new Event('submit'));
    await fixture.whenStable();
  };

  it('registra l\'utente e va al login con la conferma', async () => {
    fill();

    await submit();

    expect(register).toHaveBeenCalledWith({
      displayName: 'Mario',
      email: 'mario@example.com',
      password: 'Password123',
    });
    expect(navigate).toHaveBeenCalledWith(['/login'], { queryParams: { registered: 'true' } });
  });

  it('non invia il form se la password non rispetta la policy', async () => {
    fill('password');

    await submit();

    expect(register).not.toHaveBeenCalled();
    expect(element.querySelector('#password-hint')?.className).toBe('field-error');
  });

  it('mostra l\'errore di conflitto restituito dall\'API', async () => {
    register.mockRejectedValue(
      new HttpErrorResponse({ status: 409, error: { detail: 'Esiste già un account registrato con questa email.' } }),
    );
    fill();

    await submit();

    expect(element.querySelector('[role="alert"]')?.textContent).toContain('Esiste già un account');
    expect(navigate).not.toHaveBeenCalled();
  });

  it.each([
    ['Password1', true],
    ['Passwor1', true],
    ['Passwo1', false],
    ['password1', false],
    ['PASSWORD1', false],
    ['Password', false],
  ])('PASSWORD_PATTERN valuta %s → %s', (value, expected) => {
    expect(PASSWORD_PATTERN.test(value)).toBe(expected);
  });
});
