import { ComponentFixture, TestBed } from '@angular/core/testing';

import { SetImage } from './set-image';

describe('SetImage', () => {
  let fixture: ComponentFixture<SetImage>;
  let element: HTMLElement;

  beforeEach(() => {
    fixture = TestBed.createComponent(SetImage);
    element = fixture.nativeElement;
  });

  it('con URL mostra l\'immagine in modalità fill', async () => {
    fixture.componentRef.setInput('src', 'https://cdn.example.com/75192.jpg');
    fixture.componentRef.setInput('alt', 'Millennium Falcon');
    await fixture.whenStable();

    const img = element.querySelector('img')!;
    expect(img.getAttribute('src')).toBe('https://cdn.example.com/75192.jpg');
    expect(img.alt).toBe('Millennium Falcon');
    expect(img.style.position).toBe('absolute');
    expect(img.getAttribute('loading')).toBe('lazy');
  });

  it('con priority non usa il caricamento lazy', async () => {
    fixture.componentRef.setInput('src', 'https://cdn.example.com/75192.jpg');
    fixture.componentRef.setInput('priority', true);
    await fixture.whenStable();

    expect(element.querySelector('img')?.getAttribute('loading')).toBe('eager');
  });

  it('senza URL e senza alt: segnaposto decorativo nascosto agli screen reader', async () => {
    await fixture.whenStable();

    const placeholder = element.querySelector('.placeholder')!;
    expect(element.querySelector('img')).toBeNull();
    expect(placeholder.getAttribute('aria-hidden')).toBe('true');
    expect(placeholder.hasAttribute('aria-label')).toBe(false);
  });

  it('senza URL ma con alt: segnaposto con etichetta', async () => {
    fixture.componentRef.setInput('alt', 'Millennium Falcon');
    await fixture.whenStable();

    const placeholder = element.querySelector('.placeholder')!;
    expect(placeholder.getAttribute('role')).toBe('img');
    expect(placeholder.getAttribute('aria-label')).toBe('Millennium Falcon');
    expect(placeholder.hasAttribute('aria-hidden')).toBe(false);
  });
});
