/** Contratti dell'API /api/playground/projects. */

export type ProjectStatus = 'ideation' | 'draft' | 'completed';

/**
 * Lavoro del portale eseguito in background: risposta a un messaggio, bozza o progetto completo.
 * Il modello locale impiega da secondi a minuti; l'API risponde subito e il client ne segue lo stato.
 */
export type JobKind = 'reply' | 'draft' | 'build';

export type JobState = 'queued' | 'running' | 'failed';

/** Tipo e stato del lavoro in corso (o dell'ultimo non riuscito) su un progetto. */
export interface JobSummary {
  kind: JobKind;
  state: JobState;
}

export interface PlaygroundJob extends JobSummary {
  /** Motivo dell'insuccesso (solo se `failed`). */
  error: string | null;
  requestedAtUtc: string;
  /** Lavori da completare prima che tocchi a questo (solo se `queued`). */
  jobsAhead: number | null;
}

/** Lavoro di un progetto nell'elenco GET /api/playground/jobs. */
export interface PlaygroundJobItem extends PlaygroundJob {
  projectId: string;
  title: string;
}

export interface PlaygroundJobList {
  items: PlaygroundJobItem[];
  /** Identifica il contenuto: ripassata come `after`, il server risponde al prossimo cambiamento. */
  version: string;
}

export function isActiveJob(job: JobSummary | null | undefined): boolean {
  return job?.state === 'queued' || job?.state === 'running';
}

export interface PlaygroundMessage {
  id: string;
  role: 'user' | 'assistant';
  content: string;
  createdAtUtc: string;
}

/** Parte della costruzione nella scheda di progetto, come l'ha capita il portale. */
export interface DesignElement {
  id: string;
  description: string;
  /** Nome del colore del catalogo Rebrickable, se la parte ne ha uno principale. */
  color: string | null;
}

/** Bozza della costruzione: l'idea descritta, senza ancora pezzi e istruzioni. */
export interface DesignDraft {
  title: string;
  summary: string;
  features: string[];
  dimensions: string | null;
  estimatedPartCount: number;
  /** Nomi dei colori del catalogo Rebrickable. */
  colors: string[];
  /** Scheda di progetto: il progetto completo conterrà tutte queste parti. */
  elements?: DesignElement[] | null;
}

export interface BuildPart {
  partNumber: string;
  name: string;
  colorName: string;
  /** Esadecimale senza `#`, se noto. */
  colorRgb: string | null;
  imageUrl: string | null;
  quantity: number;
  /** Pezzi posseduti nella collezione; `null` se il confronto non è richiesto. */
  ownedQuantity: number | null;
  /** Pezzi da procurarsi; `null` se il confronto non è richiesto. */
  missingQuantity: number | null;
}

export interface BuildStep {
  number: number;
  title: string;
  instructions: string;
  parts: BuildPart[];
}

export interface PartAvailability {
  requiredPartCount: number;
  missingPartCount: number;
  missingLineCount: number;
}

/** Progetto completo: istruzioni passo passo e distinta dei pezzi. */
export interface Build {
  /** Versione del progetto completo (cambia a ogni rigenerazione): fa parte dell'indirizzo delle immagini. */
  version: number;
  title: string;
  description: string;
  dimensions: string | null;
  difficulty: string | null;
  partCount: number;
  parts: BuildPart[];
  steps: BuildStep[];
  /** Confronto con la collezione; `null` se non richiesto. */
  availability: PartAvailability | null;
  /** Modello verificato dal motore di costruzione: immagini dei passi e file LDraw disponibili. */
  hasModel: boolean;
  /** Adattamenti applicati dal motore per rendere il modello costruibile. */
  warnings: string[];
}

export interface PlaygroundProject {
  id: string;
  title: string;
  status: ProjectStatus;
  useOwnedPartsOnly: boolean;
  highlightMissingParts: boolean;
  /** Il portale propone di generare la bozza. */
  isReadyForDraft: boolean;
  draftVersion: number;
  /** Versione dello schizzo 3D mostrato come anteprima del risultato (0 = nessuna anteprima). */
  previewVersion: number;
  partCount: number;
  coverColorRgb: string | null;
  canSendMessages: boolean;
  messages: PlaygroundMessage[];
  draft: DesignDraft | null;
  build: Build | null;
  /** Lavoro del portale in attesa, in corso o non riuscito; `null` se non ce n'è. */
  job: PlaygroundJob | null;
  createdAtUtc: string;
  updatedAtUtc: string;
}

export interface PlaygroundProjectListItem {
  id: string;
  title: string;
  status: ProjectStatus;
  partCount: number;
  draftVersion: number;
  /** Versione dell'anteprima (0 = nessuna). */
  previewVersion: number;
  /** Versione del progetto completo (0 = non ancora generato). */
  buildVersion: number;
  coverColorRgb: string | null;
  useOwnedPartsOnly: boolean;
  job: JobSummary | null;
  createdAtUtc: string;
  updatedAtUtc: string;
}

export interface PlaygroundProjectList {
  items: PlaygroundProjectListItem[];
  totalCount: number;
  page: number;
  pageSize: number;
}

/** Oltre alle fasi: progetti a cui il portale sta lavorando e quelli con l'ultima richiesta non riuscita. */
export type ProjectStatusFilter = 'all' | ProjectStatus | 'working' | 'failed';

export type ProjectSort = '-updated' | 'updated' | '-created' | 'title' | '-title' | 'parts' | '-parts';

export interface ProjectFilters {
  title: string;
  status: ProjectStatusFilter;
  sort: ProjectSort;
  page: number;
}

export interface CreateProjectRequest {
  idea: string;
  useOwnedPartsOnly: boolean;
  highlightMissingParts: boolean;
}

export interface UpdateProjectRequest {
  title: string;
  useOwnedPartsOnly: boolean;
  highlightMissingParts: boolean;
}
