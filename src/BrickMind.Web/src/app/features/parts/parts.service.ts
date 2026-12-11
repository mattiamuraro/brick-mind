import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import { PartRecognitionResult, SetLooseResponse } from './parts.models';

/**
 * Operazioni sull'inventario dei pezzi che non sono semplici letture (queste usano httpResource nei
 * componenti): scritture e riconoscimento da foto.
 */
@Injectable({ providedIn: 'root' })
export class PartsService {
  private readonly http = inject(HttpClient);

  /** Imposta i pezzi sfusi posseduti di un pezzo in un colore (0 li rimuove). */
  setLoose(partNumber: string, colorId: number, quantity: number): Promise<SetLooseResponse> {
    return firstValueFrom(
      this.http.put<SetLooseResponse>(
        `/api/parts/${encodeURIComponent(partNumber)}/colors/${colorId}/loose`,
        {
          quantity,
        },
      ),
    );
  }

  /** Riconosce il pezzo in una foto: restituisce i candidati del catalogo, non salva nulla. */
  recognize(image: Blob): Promise<PartRecognitionResult> {
    const body = new FormData();
    body.append('image', image, 'photo.jpg');
    return firstValueFrom(this.http.post<PartRecognitionResult>('/api/recognition/parts', body));
  }
}
