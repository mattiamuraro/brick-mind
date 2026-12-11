import { DecimalPipe, PercentPipe } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  effect,
  inject,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { RouterLink } from '@angular/router';

import { toErrorMessage } from '../../../core/http/problem-details';
import { captureFrame, prepareImage } from '../../sets/set-scanner/prepare-image';
import { SetImage } from '../../sets/shared/set-image';
import { PartRecognitionResult } from '../parts.models';
import { PartsService } from '../parts.service';
import { PartStatusBadge } from '../shared/part-status-badge';

/**
 * Ricerca di un pezzo da foto: l'utente inquadra il pezzo con la fotocamera (o carica una foto), il server propone i
 * pezzi del catalogo più probabili. Dai risultati si apre la scheda del pezzo oppure si prosegue con la ricerca
 * testuale del nome riconosciuto (emesso con {@link search}).
 */
@Component({
  selector: 'bm-part-scanner',
  imports: [DecimalPipe, PercentPipe, RouterLink, PartStatusBadge, SetImage],
  templateUrl: './part-scanner.html',
  styleUrl: './part-scanner.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PartScanner {
  private readonly parts = inject(PartsService);

  /** Testo da cercare nell'elenco (nome del pezzo riconosciuto). */
  readonly search = output<string>();

  private readonly video = viewChild<ElementRef<HTMLVideoElement>>('video');
  private readonly stream = signal<MediaStream | null>(null);

  /** La fotocamera dal vivo richiede un contesto sicuro (HTTPS o localhost). */
  protected readonly cameraSupported =
    typeof navigator !== 'undefined' && !!navigator.mediaDevices?.getUserMedia;
  protected readonly cameraActive = signal(false);
  /** Il video ha dimensioni note: prima lo scatto produrrebbe un'immagine vuota. */
  protected readonly cameraReady = signal(false);
  protected readonly photoUrl = signal<string | null>(null);
  protected readonly recognizing = signal(false);
  protected readonly result = signal<PartRecognitionResult | null>(null);
  protected readonly errorMessage = signal<string | null>(null);

  constructor() {
    // Il <video> esiste solo dopo il rendering del ramo "fotocamera attiva", che nell'app zoneless
    // avviene in modo asincrono: lo stream si collega quando entrambi sono disponibili.
    effect(() => {
      const video = this.video()?.nativeElement;
      const stream = this.stream();
      if (video && video.srcObject !== stream) {
        video.srcObject = stream;
      }
    });

    inject(DestroyRef).onDestroy(() => {
      this.stopCamera();
      this.setPhoto(null);
    });
  }

  protected async startCamera(): Promise<void> {
    this.close();
    try {
      this.stream.set(
        await navigator.mediaDevices.getUserMedia({
          video: { facingMode: 'environment', width: { ideal: 1920 }, height: { ideal: 1080 } },
          audio: false,
        }),
      );
    } catch {
      this.errorMessage.set(
        'Impossibile accedere alla fotocamera. Controlla i permessi del browser oppure carica una foto.',
      );
      return;
    }

    this.cameraReady.set(false);
    this.cameraActive.set(true);
  }

  protected stopCamera(): void {
    this.stream()
      ?.getTracks()
      .forEach((track) => track.stop());
    this.stream.set(null);
    this.cameraActive.set(false);
    this.cameraReady.set(false);
  }

  protected async capture(): Promise<void> {
    const video = this.video()?.nativeElement;
    const frame = video ? await captureFrame(video) : null;
    this.stopCamera();

    if (!frame) {
      this.errorMessage.set('Impossibile scattare la foto. Riprova.');
      return;
    }
    await this.recognize(frame);
  }

  protected async onFileSelected(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    // Permette di riselezionare lo stesso file.
    input.value = '';

    if (!file) return;
    if (!file.type.startsWith('image/')) {
      this.errorMessage.set('Seleziona un file immagine.');
      return;
    }

    await this.recognize(await prepareImage(file));
  }

  private async recognize(image: Blob): Promise<void> {
    this.setPhoto(image);
    this.result.set(null);
    this.errorMessage.set(null);
    this.recognizing.set(true);
    try {
      this.result.set(await this.parts.recognize(image));
    } catch (error) {
      this.errorMessage.set(toErrorMessage(error));
    } finally {
      this.recognizing.set(false);
    }
  }

  protected searchFor(text: string): void {
    this.search.emit(text);
    this.close();
  }

  protected close(): void {
    this.result.set(null);
    this.errorMessage.set(null);
    this.setPhoto(null);
  }

  private setPhoto(image: Blob | null): void {
    const previous = this.photoUrl();
    if (previous) URL.revokeObjectURL(previous);
    this.photoUrl.set(
      image && typeof URL.createObjectURL === 'function' ? URL.createObjectURL(image) : null,
    );
  }
}
