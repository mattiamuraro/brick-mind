import { signal } from '@angular/core';

import {
  Build,
  DesignDraft,
  PlaygroundJob,
  PlaygroundJobItem,
  PlaygroundProject,
  PlaygroundProjectList,
  PlaygroundProjectListItem,
} from './playground.models';

/** Dati di esempio condivisi dai test della feature. */
export function draft(overrides: Partial<DesignDraft> = {}): DesignDraft {
  return {
    title: 'Faro sulla scogliera',
    summary: 'Un faro a strisce bianche e rosse su una scogliera.',
    features: ['Luce in cima', 'Scogliera in grigio'],
    dimensions: 'circa 16 x 16 bottoncini',
    estimatedPartCount: 350,
    colors: ['Red', 'White'],
    ...overrides,
  };
}

export function build(overrides: Partial<Build> = {}): Build {
  return {
    version: 1,
    title: 'Faro sulla scogliera',
    description: 'Progetto completo del faro.',
    dimensions: 'circa 16 x 16 bottoncini',
    difficulty: 'Media',
    hasModel: true,
    warnings: [],
    partCount: 8,
    parts: [
      {
        partNumber: '3001',
        name: 'Brick 2 x 4',
        colorName: 'Red',
        colorRgb: 'C91A09',
        imageUrl: null,
        quantity: 6,
        ownedQuantity: null,
        missingQuantity: null,
      },
      {
        partNumber: '3003',
        name: 'Brick 2 x 2',
        colorName: 'White',
        colorRgb: 'FFFFFF',
        imageUrl: null,
        quantity: 2,
        ownedQuantity: null,
        missingQuantity: null,
      },
    ],
    steps: [
      {
        number: 1,
        title: 'Base',
        instructions: 'Posa i mattoncini rossi.',
        parts: [
          {
            partNumber: '3001',
            name: 'Brick 2 x 4',
            colorName: 'Red',
            colorRgb: 'C91A09',
            imageUrl: null,
            quantity: 6,
            ownedQuantity: null,
            missingQuantity: null,
          },
        ],
      },
      {
        number: 2,
        title: 'Cima',
        instructions: 'Aggiungi i mattoncini bianchi.',
        parts: [
          {
            partNumber: '3003',
            name: 'Brick 2 x 2',
            colorName: 'White',
            colorRgb: 'FFFFFF',
            imageUrl: null,
            quantity: 2,
            ownedQuantity: null,
            missingQuantity: null,
          },
        ],
      },
    ],
    availability: null,
    ...overrides,
  };
}

/** Build con il confronto rispetto alla collezione: manca un mattoncino bianco. */
export function buildWithAvailability(): Build {
  const base = build();
  return build({
    parts: [
      { ...base.parts[0], ownedQuantity: 10, missingQuantity: 0 },
      { ...base.parts[1], ownedQuantity: 1, missingQuantity: 1 },
    ],
    availability: { requiredPartCount: 8, missingPartCount: 1, missingLineCount: 1 },
  });
}

export function project(overrides: Partial<PlaygroundProject> = {}): PlaygroundProject {
  return {
    id: 'p1',
    title: 'Faro sulla scogliera',
    status: 'ideation',
    useOwnedPartsOnly: false,
    highlightMissingParts: false,
    isReadyForDraft: false,
    draftVersion: 0,
    previewVersion: 0,
    partCount: 0,
    coverColorRgb: null,
    canSendMessages: true,
    messages: [
      { id: 'm1', role: 'user', content: 'Vorrei un faro', createdAtUtc: '2026-12-07T10:00:00Z' },
      { id: 'm2', role: 'assistant', content: 'Quanto dovrebbe essere alto?', createdAtUtc: '2026-12-07T10:00:05Z' },
    ],
    draft: null,
    build: null,
    job: null,
    createdAtUtc: '2026-12-07T10:00:00Z',
    updatedAtUtc: '2026-12-07T10:00:05Z',
    ...overrides,
  };
}

export function draftProject(overrides: Partial<PlaygroundProject> = {}): PlaygroundProject {
  return project({
    status: 'draft',
    isReadyForDraft: true,
    draftVersion: 1,
    previewVersion: 1,
    partCount: 350,
    coverColorRgb: 'C91A09',
    draft: draft(),
    ...overrides,
  });
}

export function completedProject(overrides: Partial<PlaygroundProject> = {}): PlaygroundProject {
  return draftProject({
    status: 'completed',
    canSendMessages: false,
    partCount: 8,
    build: build(),
    ...overrides,
  });
}

export function projectListItem(overrides: Partial<PlaygroundProjectListItem> = {}): PlaygroundProjectListItem {
  return {
    id: 'p1',
    title: 'Faro sulla scogliera',
    status: 'draft',
    partCount: 350,
    draftVersion: 1,
    previewVersion: 0,
    buildVersion: 0,
    coverColorRgb: 'C91A09',
    useOwnedPartsOnly: false,
    job: null,
    createdAtUtc: '2026-12-07T10:00:00Z',
    updatedAtUtc: '2026-12-07T10:00:05Z',
    ...overrides,
  };
}

export function projectList(
  items: PlaygroundProjectListItem[],
  overrides: Partial<PlaygroundProjectList> = {},
): PlaygroundProjectList {
  return { items, totalCount: items.length, page: 1, pageSize: 24, ...overrides };
}

/** Lavoro del portale in background (di default: progetto completo in corso). */
export function job(overrides: Partial<PlaygroundJob> = {}): PlaygroundJob {
  return {
    kind: 'build',
    state: 'running',
    error: null,
    requestedAtUtc: new Date(Date.now() - 3.5 * 60_000).toISOString(),
    jobsAhead: null,
    ...overrides,
  };
}

/** Sostituto di {@link PlaygroundJobs} per i test dei componenti: le revisioni si cambiano a mano. */
export function fakePlaygroundJobs() {
  const revisions = signal<Record<string, number>>({});
  const version = signal(0);
  return {
    revisions,
    version,
    activeCount: signal(0),
    jobs: signal<PlaygroundJobItem[]>([]),
    revision: (projectId: string) => revisions()[projectId] ?? 0,
    /** Numero di controlli richiesti dai componenti. */
    refreshCalls: 0,
    refresh() {
      this.refreshCalls++;
    },
    start() {},
    stop() {},
    /** Simula una variazione del lavoro del progetto rilevata dal controllo periodico. */
    bump(projectId: string) {
      revisions.update((r) => ({ ...r, [projectId]: (r[projectId] ?? 0) + 1 }));
      version.update((v) => v + 1);
    },
  };
}
