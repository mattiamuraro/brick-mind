import { registerLocaleData } from '@angular/common';
import localeIt from '@angular/common/locales/it';
import { LOCALE_ID } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';

import { Build } from '../playground.models';
import { build, buildWithAvailability } from '../testing';
import { BuildView } from './build-view';

describe('BuildView', () => {
  let fixture: ComponentFixture<BuildView>;
  let element: HTMLElement;

  beforeEach(() => {
    registerLocaleData(localeIt);
    TestBed.configureTestingModule({ providers: [{ provide: LOCALE_ID, useValue: 'it' }] });
  });

  const render = async (value: Build) => {
    fixture = TestBed.createComponent(BuildView);
    element = fixture.nativeElement;
    fixture.componentRef.setInput('build', value);
    fixture.componentRef.setInput('projectId', 'p1');
    await fixture.whenStable();
  };

  const rows = () => Array.from(element.querySelectorAll('.parts-table tbody tr'));

  it('mostra distinta, colori e istruzioni passo passo', async () => {
    await render(build());

    expect(rows().length).toBe(2);
    expect(rows()[0].textContent).toContain('Brick 2 x 4');
    expect(rows()[0].textContent).toContain('3001');
    expect(rows()[0].querySelector<HTMLElement>('.swatch')!.style.background).toContain('rgb(201, 26, 9)');
    const steps = element.querySelectorAll('.steps > li');
    expect(steps.length).toBe(2);
    expect(steps[0].querySelector('h4')?.textContent).toContain('Passo 1 · Base');
    expect(steps[0].textContent).toContain('6 × Brick 2 x 4 (Red)');
    expect(element.textContent).toContain('Media');
  });

  it('senza confronto non mostra le colonne dei pezzi posseduti', async () => {
    await render(build());

    expect(element.querySelector('thead')?.textContent).not.toContain('Mancanti');
    expect(element.querySelector('.alert')).toBeNull();
  });

  it('con il confronto evidenzia i pezzi mancanti e consente di filtrarli', async () => {
    await render(buildWithAvailability());

    expect(element.querySelector('thead')?.textContent).toContain('Mancanti');
    expect(element.querySelector('[role="status"]')?.textContent).toContain('Ti manca 1 pezzo su 8');
    expect(rows().map((r) => r.classList.contains('missing'))).toEqual([false, true]);

    const checkbox = element.querySelector<HTMLInputElement>('input[type="checkbox"]')!;
    checkbox.click();
    await fixture.whenStable();

    expect(rows().length).toBe(1);
    expect(rows()[0].textContent).toContain('Brick 2 x 2');
  });

  it('se non manca nulla lo dice esplicitamente', async () => {
    const complete = buildWithAvailability();
    await render({
      ...complete,
      parts: complete.parts.map((p) => ({ ...p, missingQuantity: 0 })),
      availability: { requiredPartCount: 8, missingPartCount: 0, missingLineCount: 0 },
    });

    expect(element.querySelector('.alert-success')?.textContent).toContain('Hai già tutti i pezzi');
    expect(element.querySelector('input[type="checkbox"]')).toBeNull();
  });

  it("mostra il modello finito, l'immagine di ogni passo e il download LDraw", async () => {
    await render(build());

    const model = element.querySelector<HTMLImageElement>('figure.model img')!;
    expect(model.getAttribute('src')).toBe('/api/playground/projects/p1/build/image?v=1');
    expect(model.alt).toContain('Faro sulla scogliera');
    const steps = element.querySelectorAll<HTMLImageElement>('.steps .step-image');
    expect(Array.from(steps).map((i) => i.getAttribute('src'))).toEqual([
      '/api/playground/projects/p1/build/image?v=1&step=1',
      '/api/playground/projects/p1/build/image?v=1&step=2',
    ]);
    expect(steps[0].alt).toContain('Passo 1');
    const download = element.querySelector<HTMLAnchorElement>('.model-actions a')!;
    expect(download.getAttribute('href')).toBe('/api/playground/projects/p1/build/model.ldr');
    expect(download.getAttribute('download')).toBe('Faro sulla scogliera.ldr');
    expect(element.querySelector('.verified')?.textContent).toContain('si incastrano');
    expect(element.querySelector('.adjustments')).toBeNull();
  });

  it('nasconde le immagini che non si caricano', async () => {
    await render(build());

    element.querySelector<HTMLImageElement>('.steps .step-image')!.dispatchEvent(new Event('error'));
    await fixture.whenStable();

    expect(element.querySelectorAll('.steps .step-image').length).toBe(1);
    expect(element.querySelector('figure.model')).not.toBeNull();
  });

  it('progetto senza modello: niente immagini né download', async () => {
    await render(build({ hasModel: false }));

    expect(element.querySelector('figure.model')).toBeNull();
    expect(element.querySelector('.step-image')).toBeNull();
    expect(element.querySelector('.model-actions')).toBeNull();
  });

  it('elenca gli adattamenti applicati dal motore', async () => {
    await render(build({ warnings: ['Sono stati eliminati 2 pezzi che non si sarebbero incastrati al resto del modello.'] }));

    const adjustments = element.querySelector('.adjustments')!;
    expect(adjustments.querySelector('h3')?.textContent).toContain('Adattamenti');
    expect(adjustments.querySelectorAll('li').length).toBe(1);
    expect(adjustments.textContent).toContain('eliminati 2 pezzi');
  });
});
