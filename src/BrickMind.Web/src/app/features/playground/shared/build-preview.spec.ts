import { ComponentFixture, TestBed } from '@angular/core/testing';

import { BuildPreview } from './build-preview';

describe('BuildPreview', () => {
  let fixture: ComponentFixture<BuildPreview>;
  let element: HTMLElement;

  beforeEach(async () => {
    fixture = TestBed.createComponent(BuildPreview);
    fixture.componentRef.setInput('projectId', 'p1');
    fixture.componentRef.setInput('title', 'Faro');
    fixture.componentRef.setInput('version', 2);
    element = fixture.nativeElement;
    await fixture.whenStable();
  });

  const image = () => element.querySelector<HTMLImageElement>('img');

  it("mostra l'immagine dell'ultimo schizzo con un testo alternativo", () => {
    expect(image()!.getAttribute('src')).toBe('/api/playground/projects/p1/preview/image?v=2');
    expect(image()!.alt).toBe('Anteprima di Faro');
    expect(element.querySelector('figcaption')!.textContent).toContain('n. 2');
  });

  it('con i soli pezzi propri usa un indirizzo diverso', async () => {
    fixture.componentRef.setInput('useOwnedPartsOnly', true);
    await fixture.whenStable();

    expect(image()!.getAttribute('src')).toBe('/api/playground/projects/p1/preview/image?v=2&owned=1');
  });

  it("se l'immagine non si carica mostra un avviso e riprova con la versione successiva", async () => {
    image()!.dispatchEvent(new Event('error'));
    await fixture.whenStable();

    expect(image()).toBeNull();
    expect(element.querySelector('.preview-fallback')!.textContent).toContain('non disponibile');

    fixture.componentRef.setInput('version', 3);
    await fixture.whenStable();

    expect(image()!.getAttribute('src')).toBe('/api/playground/projects/p1/preview/image?v=3');
  });

  it("durante l'elaborazione segnala che l'anteprima sta per cambiare", async () => {
    fixture.componentRef.setInput('updating', true);
    await fixture.whenStable();

    expect(element.querySelector('figure')!.getAttribute('aria-busy')).toBe('true');
    expect(element.querySelector('figcaption')!.textContent).toContain('Aggiornamento');
  });
});
