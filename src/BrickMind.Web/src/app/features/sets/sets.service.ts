import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import {
  CatalogSet,
  CreateUserSetRequest,
  SetRecognitionResult,
  UpdateUserSetRequest,
  UserSet,
} from './sets.models';

/** Operazioni di scrittura e ricerca nel catalogo per la collezione di set. */
@Injectable({ providedIn: 'root' })
export class SetsService {
  private readonly http = inject(HttpClient);

  lookup(setNumber: string): Promise<CatalogSet> {
    return firstValueFrom(this.http.get<CatalogSet>(`/api/catalog/sets/${encodeURIComponent(setNumber.trim())}`));
  }

  /** Riconosce il set in una foto: restituisce candidati da confermare, non salva nulla. */
  recognize(image: Blob): Promise<SetRecognitionResult> {
    const body = new FormData();
    body.append('image', image, 'photo.jpg');
    return firstValueFrom(this.http.post<SetRecognitionResult>('/api/recognition/sets', body));
  }

  create(request: CreateUserSetRequest): Promise<UserSet> {
    return firstValueFrom(this.http.post<UserSet>('/api/sets', request));
  }

  update(id: string, request: UpdateUserSetRequest): Promise<UserSet> {
    return firstValueFrom(this.http.put<UserSet>(`/api/sets/${id}`, request));
  }

  delete(id: string): Promise<void> {
    return firstValueFrom(this.http.delete<void>(`/api/sets/${id}`));
  }
}
