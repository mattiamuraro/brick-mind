import { registerLocaleData } from '@angular/common';
import localeIt from '@angular/common/locales/it';
import { LOCALE_ID } from '@angular/core';
import { TestBed } from '@angular/core/testing';

import { draft } from '../testing';
import { DraftCard } from './draft-card';

describe('DraftCard', () => {
  beforeEach(() => {
    registerLocaleData(localeIt);
    TestBed.configureTestingModule({ providers: [{ provide: LOCALE_ID, useValue: 'it' }] });
  });

  const render = (value = draft(), version = 2) => {
    const fixture = TestBed.createComponent(DraftCard);
    fixture.componentRef.setInput('draft', value);
    fixture.componentRef.setInput('version', version);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  };

  it('mostra titolo, versione, riassunto, caratteristiche e dati principali', () => {
    const element = render(draft({ estimatedPartCount: 1350 }));

    expect(element.querySelector('h3')?.textContent).toBe('Faro sulla scogliera');
    expect(element.textContent).toContain('Bozza n. 2');
    expect(element.textContent).toContain('Un faro a strisce bianche e rosse');
    expect(Array.from(element.querySelectorAll('.features li')).map((li) => li.textContent)).toEqual([
      'Luce in cima',
      'Scogliera in grigio',
    ]);
    expect(element.textContent).toContain('1.350');
    expect(element.textContent).toContain('Red, White');
    expect(element.textContent).toContain('circa 16 x 16 bottoncini');
  });

  it('mostra la scheda con le parti della costruzione', () => {
    const element = render(
      draft({
        elements: [
          { id: 'torre', description: 'Torre cilindrica a strisce', color: 'Red' },
          { id: 'scoglio', description: 'Scoglio irregolare', color: null },
        ],
      }),
    );

    expect(Array.from(element.querySelectorAll('.elements li')).map((li) => li.textContent?.trim())).toEqual([
      'Torre cilindrica a strisce (Red)',
      'Scoglio irregolare',
    ]);
  });

  it('omette le sezioni vuote', () => {
    const element = render(draft({ features: [], colors: [], dimensions: null }));

    expect(element.querySelector('.features')).toBeNull();
    expect(element.querySelector('.elements')).toBeNull();
    expect(element.textContent).not.toContain('Dimensioni');
    expect(element.textContent).not.toContain('Colori');
  });
});
