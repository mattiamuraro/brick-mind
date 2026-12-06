import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';

import { CurrentUser } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { Shell } from './shell';

describe('Shell', () => {
  let fixture: ComponentFixture<Shell>;
  let element: HTMLElement;
  let logout: ReturnType<typeof vi.fn>;
  let navigate: ReturnType<typeof vi.spyOn>;

  beforeEach(async () => {
    logout = vi.fn().mockResolvedValue(undefined);
    const currentUser = signal<CurrentUser | null>({ id: '1', email: 'mario@example.com', displayName: 'Mario' });

    await TestBed.configureTestingModule({
      imports: [Shell],
      providers: [provideRouter([]), { provide: AuthService, useValue: { currentUser, logout } }],
    }).compileComponents();

    navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    fixture = TestBed.createComponent(Shell);
    element = fixture.nativeElement;
    await fixture.whenStable();
  });

  const logoutButton = () =>
    Array.from(element.querySelectorAll('button')).find((b) => b.textContent?.includes('Esci'))!;

  it('mostra il nome dell\'utente e il link per saltare al contenuto', () => {
    expect(element.querySelector('.user-name')?.textContent).toContain('Mario');
    expect(element.querySelector('.skip-link')?.getAttribute('href')).toBe('#main-content');
  });

  it('mostra la navigazione principale verso home e set', () => {
    const nav = element.querySelector('nav[aria-label="Navigazione principale"]')!;
    const links = Array.from(nav.querySelectorAll('a')).map((a) => [a.textContent?.trim(), a.getAttribute('href')]);

    expect(links).toEqual([
      ['Home', '/home'],
      ['I miei set', '/sets'],
    ]);
  });

  it('effettua il logout e torna al login', async () => {
    logoutButton().click();
    await fixture.whenStable();

    expect(logout).toHaveBeenCalledOnce();
    expect(navigate).toHaveBeenCalledWith(['/login']);
  });

  it('torna al login anche se il logout lato server fallisce', async () => {
    logout.mockRejectedValue(new Error('network'));

    logoutButton().click();
    await fixture.whenStable();

    expect(navigate).toHaveBeenCalledWith(['/login']);
  });
});
