import { safeReturnUrl } from './safe-return-url';

describe('safeReturnUrl', () => {
  it.each([undefined, null, ''])('restituisce /home per valore vuoto (%s)', (value) => {
    expect(safeReturnUrl(value)).toBe('/home');
  });

  it('mantiene un percorso interno', () => {
    expect(safeReturnUrl('/home?tab=1')).toBe('/home?tab=1');
  });

  it.each(['https://evil.com', '//evil.com', '/\\evil.com', 'home'])(
    'rifiuta URL esterni o non assoluti (%s)',
    (value) => {
      expect(safeReturnUrl(value)).toBe('/home');
    },
  );

  it.each(['/login', '/register?x=1'])('evita di tornare alle pagine di autenticazione (%s)', (value) => {
    expect(safeReturnUrl(value)).toBe('/home');
  });
});
