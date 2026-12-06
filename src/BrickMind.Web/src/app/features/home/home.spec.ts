import { registerLocaleData } from '@angular/common';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import localeIt from '@angular/common/locales/it';
import { LOCALE_ID } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';

import { Home } from './home';

describe('Home', () => {
  let fixture: ComponentFixture<Home>;
  let http: HttpTestingController;
  let element: HTMLElement;

  beforeEach(async () => {
    registerLocaleData(localeIt);
    await TestBed.configureTestingModule({
      imports: [Home],
      providers: [provideHttpClient(), provideHttpClientTesting(), { provide: LOCALE_ID, useValue: 'it' }],
    }).compileComponents();

    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(Home);
    element = fixture.nativeElement;
    fixture.detectChanges();
  });

  afterEach(() => http.verify());

  it('mostra lo stato di caricamento', () => {
    expect(element.querySelector('h1')?.textContent).toContain('Caricamento');
    http.expectOne('/api/dashboard');
  });

  it('mostra il benvenuto con nome e data di iscrizione', async () => {
    http.expectOne('/api/dashboard').flush({ displayName: 'Mario', memberSinceUtc: '2026-03-15T10:00:00Z' });
    await fixture.whenStable();

    expect(element.querySelector('h1')?.textContent).toContain('Benvenuto, Mario!');
    expect(element.querySelector('.member-since')?.textContent).toContain('15 marzo 2026');
    expect(element.querySelector('.counters')).not.toBeNull();
  });

  it('mostra un errore e consente di riprovare', async () => {
    http.expectOne('/api/dashboard').flush(null, { status: 500, statusText: 'Error' });
    await fixture.whenStable();

    expect(element.querySelector('[role="alert"]')?.textContent).toContain('Impossibile caricare');

    element.querySelector<HTMLButtonElement>('button')!.click();
    // Non usare whenStable qui: attenderebbe la richiesta HTTP ancora aperta.
    TestBed.tick();
    http.expectOne('/api/dashboard').flush({ displayName: 'Mario', memberSinceUtc: '2026-03-15T10:00:00Z' });
    await fixture.whenStable();

    expect(element.querySelector('h1')?.textContent).toContain('Benvenuto, Mario!');
  });
});
