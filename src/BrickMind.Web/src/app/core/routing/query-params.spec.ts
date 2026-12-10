import { intParam, oneOfParam, textParam } from './query-params';

describe('query-params', () => {
  it('textParam: testo o stringa vuota', () => {
    expect(textParam({ q: 'faro' }, 'q')).toBe('faro');
    expect(textParam({}, 'q')).toBe('');
    expect(textParam({ q: ['a', 'b'] }, 'q')).toBe('');
  });

  it('oneOfParam: solo i valori ammessi', () => {
    const allowed = ['a', 'b'] as const;
    expect(oneOfParam({ k: 'b' }, 'k', allowed, 'a')).toBe('b');
    expect(oneOfParam({ k: 'c' }, 'k', allowed, 'a')).toBe('a');
    expect(oneOfParam({}, 'k', allowed, 'a')).toBe('a');
  });

  it('intParam: interi dal minimo in su', () => {
    expect(intParam({ n: '3' }, 'n', 1)).toBe(3);
    expect(intParam({ n: '0' }, 'n', 0)).toBe(0);
    expect(intParam({ n: '0' }, 'n', 1)).toBeNull();
    expect(intParam({ n: '1.5' }, 'n', 1)).toBeNull();
    expect(intParam({ n: '' }, 'n', 0)).toBeNull();
    expect(intParam({ n: 'x' }, 'n', 0)).toBeNull();
    expect(intParam({}, 'n', 0)).toBeNull();
  });
});
