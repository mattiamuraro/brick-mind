import { registerLocaleData } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import localeIt from '@angular/common/locales/it';
import { LOCALE_ID } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';

import { PartRecognitionResult } from '../parts.models';
import { PartsService } from '../parts.service';
import { recognizedPart } from '../testing';
import { PartScanner } from './part-scanner';

describe('PartScanner', () => {
  let fixture: ComponentFixture<PartScanner>;
  let element: HTMLElement;
  let service: { recognize: ReturnType<typeof vi.fn> };
  let searched: string[];

  const result = (overrides: Partial<PartRecognitionResult> = {}): PartRecognitionResult => ({
    candidates: [
      recognizedPart({ matchedBy: 'number', ownedQuantity: 3 }),
      recognizedPart({
        partNumber: '3020',
        name: 'Plate 2 x 4',
        colorId: null,
        colorName: null,
        status: 'retired',
        confidence: 0.4,
      }),
    ],
    searchText: 'Brick 2 x 4',
    colorName: 'Red',
    description: 'Un mattoncino rosso',
    ...overrides,
  });

  beforeEach(async () => {
    registerLocaleData(localeIt);
    service = { recognize: vi.fn().mockResolvedValue(result()) };

    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: LOCALE_ID, useValue: 'it' },
        { provide: PartsService, useValue: service },
      ],
    });
    fixture = TestBed.createComponent(PartScanner);
    element = fixture.nativeElement;
    searched = [];
    fixture.componentInstance.search.subscribe((text) => searched.push(text));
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

  const photo = () => new File(['x'], 'pezzo.jpg', { type: 'image/jpeg' });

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
      fixture = TestBed.createComponent(PartScanner);
      element = fixture.nativeElement;
      await fixture.whenStable();
    });

    afterEach(() => {
      vi.restoreAllMocks();
      delete (navigator as { mediaDevices?: unknown }).mediaDevices;
    });

    const openCamera = async () => {
      button('Cerca con la fotocamera')!.click();
      await fixture.whenStable();
      const video = element.querySelector('video')!;
      Object.defineProperty(video, 'videoWidth', { value: 1920 });
      Object.defineProperty(video, 'videoHeight', { value: 1080 });
      video.dispatchEvent(new Event('loadedmetadata'));
      await fixture.whenStable();
      return video;
    };

    const stubCanvas = (blob: Blob | null) => {
      vi.spyOn(HTMLCanvasElement.prototype, 'getContext').mockReturnValue({
        drawImage: vi.fn(),
      } as unknown as CanvasRenderingContext2D);
      vi.spyOn(HTMLCanvasElement.prototype, 'toBlob').mockImplementation((callback) =>
        callback(blob),
      );
    };

    it('offre sia la fotocamera sia il caricamento di una foto', () => {
      expect(button('Cerca con la fotocamera')).toBeDefined();
      expect(element.textContent).toContain('Carica una foto');
    });

    it("collega lo stream all'anteprima e abilita lo scatto quando il video è pronto", async () => {
      button('Cerca con la fotocamera')!.click();
      await fixture.whenStable();

      const video = element.querySelector('video')!;
      expect(video.srcObject).toBe(stream);
      expect(button('Scatta e cerca')!.disabled).toBe(true);

      video.dispatchEvent(new Event('loadedmetadata'));
      await fixture.whenStable();

      expect(button('Scatta e cerca')!.disabled).toBe(false);
    });

    it('scatta, spegne la fotocamera e mostra i pezzi trovati', async () => {
      const frame = new Blob([new Uint8Array([7])], { type: 'image/jpeg' });
      stubCanvas(frame);
      await openCamera();

      button('Scatta e cerca')!.click();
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

      button('Scatta e cerca')!.click();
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

      button('Cerca con la fotocamera')!.click();
      await fixture.whenStable();

      expect(element.querySelector('video')).toBeNull();
      expect(element.querySelector('[role=alert]')?.textContent).toContain(
        'Impossibile accedere alla fotocamera',
      );
      expect(element.querySelector('input[type=file]')).not.toBeNull();
    });

    it('annulla o chiudendo la pagina spegne la fotocamera', async () => {
      button('Cerca con la fotocamera')!.click();
      await fixture.whenStable();
      button('Annulla')!.click();
      await fixture.whenStable();

      expect(stop).toHaveBeenCalledTimes(1);
      expect(element.querySelector('video')).toBeNull();

      button('Cerca con la fotocamera')!.click();
      await fixture.whenStable();
      fixture.destroy();

      expect(stop).toHaveBeenCalledTimes(2);
    });
  });

  it('mostra solo il pulsante finché non si carica una foto', () => {
    expect(element.textContent).toContain('Cerca da una foto');
    expect(element.querySelector('.panel')).toBeNull();
  });

  it('invia la foto e mostra i pezzi trovati con link alla scheda', async () => {
    await selectFile(photo());

    expect(service.recognize).toHaveBeenCalledOnce();
    const links = Array.from(element.querySelectorAll<HTMLAnchorElement>('.candidate'));
    expect(links.map((a) => a.getAttribute('href'))).toEqual(['/parts/3001', '/parts/3020']);
    expect(links[0].textContent).toContain('Red');
    expect(links[0].textContent).toContain('Codice letto sul pezzo');
    expect(links[0].textContent).toContain('Ne possiedi 3');
    expect(links[1].textContent).toContain('Fuori produzione');
    expect(element.textContent).toContain('2 pezzi trovati');
    expect(element.textContent).toContain('Nella foto: Un mattoncino rosso');
  });

  it('propone di continuare con la ricerca testuale e chiude il pannello', async () => {
    await selectFile(photo());

    button('Cerca «Brick 2 x 4»')!.click();
    await fixture.whenStable();

    expect(searched).toEqual(['Brick 2 x 4']);
    expect(element.querySelector('.panel')).toBeNull();
  });

  it('segnala quando nessun pezzo corrisponde', async () => {
    service.recognize.mockResolvedValue(result({ candidates: [], searchText: null }));

    await selectFile(photo());

    expect(element.textContent).toContain('Nessun pezzo del catalogo corrisponde alla foto.');
    expect(button('Cerca «')).toBeUndefined();
  });

  it("mostra l'errore del server", async () => {
    service.recognize.mockRejectedValue(
      new HttpErrorResponse({
        status: 503,
        error: { detail: 'Il riconoscimento da foto non è configurato su questo server.' },
      }),
    );

    await selectFile(photo());

    expect(element.querySelector('[role=alert]')?.textContent).toContain('non è configurato');
  });

  it('rifiuta i file che non sono immagini senza chiamare il server', async () => {
    await selectFile(new File(['x'], 'doc.pdf', { type: 'application/pdf' }));

    expect(service.recognize).not.toHaveBeenCalled();
    expect(element.querySelector('[role=alert]')?.textContent).toContain(
      'Seleziona un file immagine.',
    );
  });
});
