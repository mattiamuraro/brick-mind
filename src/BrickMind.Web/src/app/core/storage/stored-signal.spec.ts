import { TestBed } from '@angular/core/testing';

import { storedSignal } from './stored-signal';

const KEY = 'bm.test.stored';

describe('storedSignal', () => {
  afterEach(() => localStorage.removeItem(KEY));

  function create() {
    return TestBed.runInInjectionContext(() => storedSignal(KEY, ['a', 'b'] as const, 'a'));
  }

  it('parte dal default senza valore salvato', () => {
    expect(create()()).toBe('a');
  });

  it('parte dal valore salvato se ammesso', () => {
    localStorage.setItem(KEY, 'b');
    expect(create()()).toBe('b');
  });

  it('ignora un valore salvato non ammesso', () => {
    localStorage.setItem(KEY, 'z');
    expect(create()()).toBe('a');
  });

  it('salva le modifiche', () => {
    const state = create();
    state.set('b');
    TestBed.tick();
    expect(localStorage.getItem(KEY)).toBe('b');
  });
});
