import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import { CreateProjectRequest, PlaygroundProject, UpdateProjectRequest } from './playground.models';

const BASE_URL = '/api/playground/projects';

/**
 * Operazioni di scrittura sui progetti del Playground (le letture usano httpResource).
 * Messaggi, bozza e progetto completo rispondono subito: il lavoro del portale prosegue in background
 * (`job` nel progetto restituito).
 */
@Injectable({ providedIn: 'root' })
export class PlaygroundService {
  private readonly http = inject(HttpClient);

  create(request: CreateProjectRequest): Promise<PlaygroundProject> {
    return firstValueFrom(this.http.post<PlaygroundProject>(BASE_URL, request));
  }

  sendMessage(id: string, content: string): Promise<PlaygroundProject> {
    return firstValueFrom(this.http.post<PlaygroundProject>(`${BASE_URL}/${id}/messages`, { content }));
  }

  /** Richiede la bozza (o una nuova bozza) dalla conversazione. */
  generateDraft(id: string): Promise<PlaygroundProject> {
    return firstValueFrom(this.http.post<PlaygroundProject>(`${BASE_URL}/${id}/draft`, null));
  }

  /** Richiede il progetto completo dalla bozza: dopo non è più modificabile. */
  generateBuild(id: string): Promise<PlaygroundProject> {
    return firstValueFrom(this.http.post<PlaygroundProject>(`${BASE_URL}/${id}/build`, null));
  }

  /** Annulla il lavoro del portale in corso, oppure archivia quello non riuscito. */
  cancelJob(id: string): Promise<PlaygroundProject> {
    return firstValueFrom(this.http.delete<PlaygroundProject>(`${BASE_URL}/${id}/job`));
  }

  /** Ripete il lavoro del portale non riuscito (risposta, bozza o progetto completo). */
  retryJob(id: string): Promise<PlaygroundProject> {
    return firstValueFrom(this.http.post<PlaygroundProject>(`${BASE_URL}/${id}/job/retry`, null));
  }

  update(id: string, request: UpdateProjectRequest): Promise<PlaygroundProject> {
    return firstValueFrom(this.http.put<PlaygroundProject>(`${BASE_URL}/${id}`, request));
  }

  delete(id: string): Promise<void> {
    return firstValueFrom(this.http.delete<void>(`${BASE_URL}/${id}`));
  }
}
