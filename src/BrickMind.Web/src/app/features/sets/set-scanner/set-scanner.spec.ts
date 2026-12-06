import { registerLocaleData } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import localeIt from '@angular/common/locales/it';
import { LOCALE_ID } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';

import { SetRecognitionResult } from '../sets.models';
import { SetsService } from '../sets.service';
import { recognitionCandidate } from '../testing';
import { SetScanner } from './set-scanner';

describe('SetScanner', () => {
  let fixture: ComponentFixture<SetScanner>;
  let element: HTMLElement;
  let service: { recognize: ReturnType<typeof vi.fn> };
  let selected: string[];

  const result = (overrides: Partial<SetRecognitionResult> = {}): SetRecognitionResult => ({
    candidates: [
      recognitionCandidate(),
      recognitionCandidate({
        setNumber: '7965-1',
        name: 'Millennium Falcon (2011)',
        confidence: 0.4,
        matchedBy: 'name',
        isAvailable: null,
        isInCollection: true,
      }),
    ],
    unmatched: [],
    description: 'Una scatola',
    ...overrides,
  });

  beforeEach(async () => {
    registerLocaleData(localeIt);
    service = { recognize: vi.fn().mockResolvedValue(result()) };

    TestBed.configureTestingModule({
      providers: [
        { provide: LOCALE_ID, useValue: 'it' },
        { provide: SetsService, useValue: service },
      ],
    });
    fixture = TestBed.createComponent(SetScanner);
    element = fixture.nativeElement;
    selected = [];
    fixture.componentInstance.selected.subscribe((n) => selected.push(n));
    await fixture.whenStable();
  });

  const selectFile = async (file: File) => {
    const input = element.querySelector<HTMLInputElement>('input[type=file]')!;
    Object.defineProperty(input, 'files', { value: [file], configurable: true });
    input.dispatchEvent(new Event('change'));
    await fixture.whenStable();
    await fixture.whenStable();
  };

  const button = (text: string) =>
    Array.from(element.querySelectorAll<HTMLButtonElement>('button')).find((b) =>
      b.textContent?.includes(text),
    );

  describe('fotocamera', () => {
    let stop: ReturnType<typeof vi.fn>;
    let stream: MediaStream;

    beforeEach(async () => {
      stop = vi.fn();
      stream = { getTracks: () => [{ stop }] } as unknown as MediaStream;
      Object.defineProperty(navigator, 'mediaDevices', {
        value: { getUserMedia: vi.fn().mockResolvedValue(stream) },
        configurable: true,
      });
      // Il supporto alla fotocamera viene letto alla creazione del componente.
      fixture = TestBed.createComponent(SetScanner);
      element = fixture.nativeElement;
      await fixture.whenStable();
    });

    afterEach(() => {
      delete (navigator as { mediaDevices?: unknown }).mediaDevices;
    });

    it("collega lo stream all'anteprima video e abilita lo scatto quando il video è pronto", async () => {
      button('Inquadra con la fotocamera')!.click();
      await fixture.whenStable();

      const video = element.querySelector('video')!;
      expect(video.srcObject).toBe(stream);
      expect(button('Scatta e riconosci')!.disabled).toBe(true);

      video.dispatchEvent(new Event('loadedmetadata'));
      await fixture.whenStable();

      expect(button('Scatta e riconosci')!.disabled).toBe(false);
    });

    const openCamera = async () => {
      button('Inquadra con la fotocamera')!.click();
      await fixture.whenStable();
      const video = element.querySelector('video')!;
      Object.defineProperty(video, 'videoWidth', { value: 1920 });
      Object.defineProperty(video, 'videoHeight', { value: 1080 });
      video.dispatchEvent(new Event('loadedmetadata'));
      await fixture.whenStable();
    };

    const stubCanvas = (blob: Blob | null) => {
      vi.spyOn(HTMLCanvasElement.prototype, 'getContext').mockReturnValue({
        drawImage: vi.fn(),
      } as unknown as CanvasRenderingContext2D);
      vi.spyOn(HTMLCanvasElement.prototype, 'toBlob').mockImplementation((callback) =>
        callback(blob),
      );
    };

    afterEach(() => vi.restoreAllMocks());

    it('scatta, spegne la fotocamera e invia il fotogramma', async () => {
      const frame = new Blob([new Uint8Array([7])], { type: 'image/jpeg' });
      stubCanvas(frame);
      await openCamera();

      button('Scatta e riconosci')!.click();
      await fixture.whenStable();
      await fixture.whenStable();

      expect(stop).toHaveBeenCalled();
      expect(element.querySelector('video')).toBeNull();
      expect(service.recognize).toHaveBeenCalledWith(frame);
      expect(element.querySelectorAll('.candidate').length).toBe(2);
    });

    it('se lo scatto non riesce mostra un errore senza inviare nulla', async () => {
      stubCanvas(null);
      await openCamera();

      button('Scatta e riconosci')!.click();
      await fixture.whenStable();

      expect(service.recognize).not.toHaveBeenCalled();
      expect(element.querySelector('[role=alert]')?.textContent).toContain(
        'Impossibile scattare la foto',
      );
    });

    it('permesso negato: spiega cosa fare e resta il caricamento da file', async () => {
      vi.mocked(navigator.mediaDevices.getUserMedia).mockRejectedValue(
        new DOMException('denied', 'NotAllowedError'),
      );

      button('Inquadra con la fotocamera')!.click();
      await fixture.whenStable();

      expect(element.querySelector('video')).toBeNull();
      expect(element.querySelector('[role=alert]')?.textContent).toContain(
        'Impossibile accedere alla fotocamera',
      );
      expect(element.querySelector('input[type=file]')).not.toBeNull();
    });

    it('chiudendo la pagina spegne la fotocamera', async () => {
      button('Inquadra con la fotocamera')!.click();
      await fixture.whenStable();

      fixture.destroy();

      expect(stop).toHaveBeenCalled();
    });

    it('annulla spegne la fotocamera', async () => {
      button('Inquadra con la fotocamera')!.click();
      await fixture.whenStable();

      button('Annulla')!.click();
      await fixture.whenStable();

      expect(stop).toHaveBeenCalled();
      expect(element.querySelector('video')).toBeNull();
    });
  });

  it('offre il caricamento di una foto con la fotocamera posteriore', () => {
    const input = element.querySelector<HTMLInputElement>('input[type=file]')!;
    expect(input.accept).toBe('image/*');
    expect(input.getAttribute('capture')).toBe('environment');
  });

  it('invia la foto e mostra i set riconosciuti senza salvare nulla', async () => {
    const file = new File([new Uint8Array([1, 2, 3])], 'box.jpg', { type: 'image/jpeg' });

    await selectFile(file);

    expect(service.recognize).toHaveBeenCalledTimes(1);
    const items = element.querySelectorAll('.candidate');
    expect(items.length).toBe(2);
    expect(items[0].textContent).toContain('Millennium Falcon');
    expect(items[0].textContent).toContain('75192-1');
    expect(items[0].textContent).toContain('90');
    expect(items[0].textContent).toContain('Disponibile');
    expect(items[0].textContent).not.toContain('Trovato per nome');
    expect(items[1].textContent).toContain('Trovato per nome');
    expect(items[1].textContent).toContain('Già nella collezione');
    expect(items[1].textContent).not.toContain('Disponibilità non nota');
    expect(selected).toEqual([]);
  });

  it('emette il numero del set scelto', async () => {
    await selectFile(new File([new Uint8Array([1])], 'box.jpg', { type: 'image/jpeg' }));

    element.querySelectorAll<HTMLButtonElement>('.candidate button')[1].click();

    expect(selected).toEqual(['7965-1']);
  });

  it('senza candidati suggerisce di riprovare o inserire il numero', async () => {
    service.recognize.mockResolvedValue(
      result({ candidates: [], unmatched: ['99999-1'], description: 'Un gatto' }),
    );

    await selectFile(new File([new Uint8Array([1])], 'cat.jpg', { type: 'image/jpeg' }));

    const alert = element.querySelector('[role=alert]')!;
    expect(alert.textContent).toContain('Nessun set riconosciuto');
    expect(alert.textContent).toContain('Un gatto');
    expect(alert.textContent).toContain('99999-1');
  });

  it('durante il riconoscimento mostra lo stato e blocca nuovi invii', async () => {
    let resolve!: (value: SetRecognitionResult) => void;
    service.recognize.mockReturnValue(new Promise<SetRecognitionResult>((r) => (resolve = r)));

    await selectFile(new File([new Uint8Array([1])], 'box.jpg', { type: 'image/jpeg' }));

    expect(element.querySelector('.recognizing')?.textContent).toContain('Riconoscimento in corso');
    expect(element.querySelector<HTMLInputElement>('input[type=file]')!.disabled).toBe(true);

    resolve(result());
    await fixture.whenStable();
    await fixture.whenStable();

    expect(element.querySelector('.recognizing')).toBeNull();
    expect(element.querySelector<HTMLInputElement>('input[type=file]')!.disabled).toBe(false);
  });

  it('svuota il campo file così la stessa foto si può reinviare', async () => {
    const input = element.querySelector<HTMLInputElement>('input[type=file]')!;
    let value = 'C:\fakepath\box.jpg';
    Object.defineProperty(input, 'value', {
      get: () => value,
      set: (v: string) => (value = v),
      configurable: true,
    });

    await selectFile(new File([new Uint8Array([1])], 'box.jpg', { type: 'image/jpeg' }));

    expect(value).toBe('');
  });

  it('un nuovo invio sostituisce i risultati precedenti', async () => {
    await selectFile(new File([new Uint8Array([1])], 'a.jpg', { type: 'image/jpeg' }));
    service.recognize.mockResolvedValue(
      result({ candidates: [recognitionCandidate({ setNumber: '10294-1', name: 'Titanic' })] }),
    );

    await selectFile(new File([new Uint8Array([2])], 'b.jpg', { type: 'image/jpeg' }));

    const items = element.querySelectorAll('.candidate');
    expect(items.length).toBe(1);
    expect(items[0].textContent).toContain('Titanic');
  });

  it('rifiuta file che non sono immagini', async () => {
    await selectFile(new File(['x'], 'doc.pdf', { type: 'application/pdf' }));

    expect(service.recognize).not.toHaveBeenCalled();
    expect(element.querySelector('[role=alert]')?.textContent).toContain(
      'Seleziona un file immagine',
    );
  });

  it("mostra l'errore del server", async () => {
    service.recognize.mockRejectedValue(
      new HttpErrorResponse({
        status: 503,
        error: { detail: 'Il servizio di riconoscimento non risponde.' },
      }),
    );

    await selectFile(new File([new Uint8Array([1])], 'box.jpg', { type: 'image/jpeg' }));

    expect(element.querySelector('[role=alert]')?.textContent).toContain(
      'Il servizio di riconoscimento non risponde.',
    );
    expect(button('Carica una foto') ?? element.querySelector('.file-button')).toBeTruthy();
  });
});
