import { ComponentFixture, TestBed } from '@angular/core/testing';

import { UpdateProjectRequest } from '../../playground.models';
import { completedProject, project } from '../../testing';
import { ProjectSettings } from './project-settings';

describe('ProjectSettings', () => {
  let fixture: ComponentFixture<ProjectSettings>;
  let element: HTMLElement;

  function create(value = project()) {
    fixture = TestBed.createComponent(ProjectSettings);
    fixture.componentRef.setInput('project', value);
    fixture.detectChanges();
    element = fixture.nativeElement;
  }

  const input = (id: string) => element.querySelector<HTMLInputElement>(id)!;
  const button = (text: string) =>
    [...element.querySelectorAll('button')].find((b) => b.textContent?.trim() === text);

  it('mostra le impostazioni del progetto', () => {
    create(project({ title: 'Faro', useOwnedPartsOnly: false }));

    expect(input('#project-title').value).toBe('Faro');
    expect(input('[formControlName="useOwnedPartsOnly"]').checked).toBe(false);
    expect(input('[formControlName="useOwnedPartsOnly"]').disabled).toBe(false);
  });

  it('salva il titolo ripulito; con i soli pezzi posseduti evidenzia sempre quelli mancanti', () => {
    create(project({ title: 'Faro' }));
    const saved: UpdateProjectRequest[] = [];
    fixture.componentInstance.save.subscribe((request) => saved.push(request));

    input('#project-title').value = '  Faro rosso  ';
    input('#project-title').dispatchEvent(new Event('input'));
    input('[formControlName="useOwnedPartsOnly"]').click();
    fixture.detectChanges();
    button('Salva')!.click();

    expect(saved).toEqual([{ title: 'Faro rosso', useOwnedPartsOnly: true, highlightMissingParts: true }]);
  });

  it('non salva un titolo vuoto', () => {
    create();
    const save = vi.fn();
    fixture.componentInstance.save.subscribe(save);

    input('#project-title').value = '';
    input('#project-title').dispatchEvent(new Event('input'));
    fixture.detectChanges();
    button('Salva')!.click();
    fixture.detectChanges();

    expect(save).not.toHaveBeenCalled();
    expect(element.querySelector('#project-title-error')).not.toBeNull();
  });

  it('blocca il vincolo sui pezzi durante la generazione e a progetto completo', () => {
    create();
    fixture.componentRef.setInput('building', true);
    fixture.detectChanges();
    expect(input('[formControlName="useOwnedPartsOnly"]').disabled).toBe(true);

    create(completedProject());
    expect(input('[formControlName="useOwnedPartsOnly"]').disabled).toBe(true);
  });

  it("chiede conferma prima dell'eliminazione e può tornare indietro", () => {
    create();
    const deleted = vi.fn();
    fixture.componentInstance.delete.subscribe(deleted);

    button('Elimina progetto')!.click();
    fixture.detectChanges();
    button('Elimina')!.click();
    expect(deleted).toHaveBeenCalledOnce();

    fixture.componentInstance.cancelDelete();
    fixture.detectChanges();
    expect(button('Elimina progetto')).toBeDefined();
  });
});
