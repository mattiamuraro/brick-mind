import { TestBed } from '@angular/core/testing';

import { Theme, THEME_STORAGE_KEY } from './theme';

describe('Theme', () => {
  let systemDark: boolean;
  let listeners: ((event: MediaQueryListEvent) => void)[];

  beforeEach(() => {
    localStorage.clear();
    delete document.documentElement.dataset['theme'];
    document.querySelector('meta[name="theme-color"]')?.remove();
    systemDark = false;
    listeners = [];
    // jsdom non implementa matchMedia.
    vi.stubGlobal(
      'matchMedia',
      (query: string) =>
        ({
          matches: systemDark,
          media: query,
          addEventListener: (_: string, listener: (event: MediaQueryListEvent) => void) => listeners.push(listener),
          removeEventListener: vi.fn(),
        }) as unknown as MediaQueryList,
    );
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    localStorage.clear();
    delete document.documentElement.dataset['theme'];
  });

  function create(): Theme {
    const theme = TestBed.inject(Theme);
    TestBed.tick();
    return theme;
  }

  it('senza una scelta salvata segue il sistema e non forza nessun tema', () => {
    systemDark = true;
    const theme = create();

    expect(theme.preference()).toBe('system');
    expect(theme.resolved()).toBe('dark');
    expect(document.documentElement.dataset['theme']).toBeUndefined();
  });

  it('segue i cambi del tema di sistema', () => {
    const theme = create();
    expect(theme.resolved()).toBe('light');

    listeners.forEach((listener) => listener({ matches: true } as MediaQueryListEvent));

    expect(theme.resolved()).toBe('dark');
  });

  it('passa al tema opposto, lo applica a <html> e lo salva', () => {
    const theme = create();

    theme.toggle();
    TestBed.tick();

    expect(theme.resolved()).toBe('dark');
    expect(document.documentElement.dataset['theme']).toBe('dark');
    expect(localStorage.getItem(THEME_STORAGE_KEY)).toBe('dark');
    expect(document.querySelector<HTMLMetaElement>('meta[name="theme-color"]')?.content).toBe('#1e1e1e');

    theme.toggle();
    TestBed.tick();

    expect(document.documentElement.dataset['theme']).toBe('light');
    expect(localStorage.getItem(THEME_STORAGE_KEY)).toBe('light');
  });

  it('ripropone la scelta salvata alla visita successiva, anche contro il tema di sistema', () => {
    systemDark = true;
    localStorage.setItem(THEME_STORAGE_KEY, 'light');

    const theme = create();

    expect(theme.resolved()).toBe('light');
    expect(document.documentElement.dataset['theme']).toBe('light');
  });

  it('ignora valori salvati non validi', () => {
    localStorage.setItem(THEME_STORAGE_KEY, 'viola');

    expect(create().preference()).toBe('system');
  });
});
