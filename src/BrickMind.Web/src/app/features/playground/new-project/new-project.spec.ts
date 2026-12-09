import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';

import { PlaygroundService } from '../playground.service';
import { project } from '../testing';
import { NewProject } from './new-project';

describe('NewProject', () => {
  let fixture: ComponentFixture<NewProject>;
  let element: HTMLElement;
  let navigate: ReturnType<typeof vi.spyOn>;
  let create: ReturnType<typeof vi.fn>;

  beforeEach(async () => {
    create = vi.fn().mockResolvedValue(project({ id: 'new-id' }));
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: PlaygroundService, useValue: { create } }],
    });
    navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    fixture = TestBed.createComponent(NewProject);
    element = fixture.nativeElement;
    await fixture.whenStable();
  });

  const typeIdea = (value: string) => {
    const textarea = element.querySelector<HTMLTextAreaElement>('#idea')!;
    textarea.value = value;
    textarea.dispatchEvent(new Event('input'));
  };

  const submit = async () => {
    element.querySelector('form')!.dispatchEvent(new Event('submit'));
    await fixture.whenStable();
  };

  const radio = (value: string) => element.querySelector<HTMLInputElement>(`input[type="radio"][value="${value}"]`)!;
  const highlight = () => element.querySelector<HTMLInputElement>('.highlight-option input');

  it('idea obbligatoria: segnala l\'errore senza chiamare l\'API', async () => {
    await submit();

    expect(create).not.toHaveBeenCalled();
    expect(element.querySelector('#idea')?.getAttribute('aria-invalid')).toBe('true');
    expect(element.querySelector('#idea-hint')?.className).toBe('field-error');
  });

  it('di default usa tutti i pezzi ed evidenzia quelli mancanti', async () => {
    typeIdea('  Un faro  ');
    await submit();

    expect(create).toHaveBeenCalledWith({ idea: 'Un faro', useOwnedPartsOnly: false, highlightMissingParts: true });
    expect(navigate).toHaveBeenCalledWith(['/playground', 'new-id'], { replaceUrl: true });
  });

  it('si può rinunciare all\'evidenziazione dei pezzi mancanti', async () => {
    highlight()!.click();
    typeIdea('Un faro');
    await submit();

    expect(create).toHaveBeenCalledWith({ idea: 'Un faro', useOwnedPartsOnly: false, highlightMissingParts: false });
  });

  it('con i soli pezzi propri l\'evidenziazione non è una scelta: il confronto è sempre attivo', async () => {
    highlight()!.click();
    radio('owned').click();
    await fixture.whenStable();

    expect(highlight()).toBeNull();

    typeIdea('Un faro');
    await submit();

    expect(create).toHaveBeenCalledWith({ idea: 'Un faro', useOwnedPartsOnly: true, highlightMissingParts: true });
  });

  it('mostra l\'errore del server e resta sulla pagina', async () => {
    create.mockRejectedValue(
      new HttpErrorResponse({ status: 503, error: { detail: 'Il progettista non risponde.' } }),
    );
    typeIdea('Un faro');
    await submit();

    expect(element.querySelector('[role="alert"]')?.textContent).toContain('Il progettista non risponde.');
    expect(navigate).not.toHaveBeenCalled();
    expect(element.querySelector<HTMLTextAreaElement>('#idea')!.value).toBe('Un faro');
  });
});
