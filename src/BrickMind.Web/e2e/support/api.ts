import type { Page, Route } from '@playwright/test';

import type { CurrentUser } from '../../src/app/core/auth/auth.models';
import type { Dashboard } from '../../src/app/features/home/dashboard.models';
import type {
  PlaygroundProject,
  PlaygroundProjectList,
  PlaygroundProjectListItem,
} from '../../src/app/features/playground/playground.models';
import type { UserSetList, UserSetListItem } from '../../src/app/features/sets/sets.models';

export const user: CurrentUser = { id: 'u1', email: 'mario@example.com', displayName: 'Mario' };

export const dashboard: Dashboard = {
  displayName: 'Mario',
  memberSinceUtc: '2026-01-10T10:00:00Z',
  parts: { total: 0, top: [], estimatedWeightGrams: 0, estimatedStackHeightMeters: 0, estimatedValueEur: 0 },
};

export function setItem(overrides: Partial<UserSetListItem> = {}): UserSetListItem {
  return {
    id: 'a1',
    setNumber: '75192-1',
    name: 'Millennium Falcon',
    year: 2017,
    numParts: 7541,
    imageUrl: null,
    isAvailable: true,
    quantity: 1,
    createdAtUtc: '2026-12-01T10:00:00Z',
    ...overrides,
  };
}

export function setList(items: UserSetListItem[]): UserSetList {
  return { items, totalCount: items.length, page: 1, pageSize: 24, partsRange: items.length ? { min: 100, max: 8000 } : null };
}

export function projectItem(overrides: Partial<PlaygroundProjectListItem> = {}): PlaygroundProjectListItem {
  return {
    id: 'p1',
    title: 'Faro sulla scogliera',
    status: 'ideation',
    partCount: 0,
    draftVersion: 0,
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

export interface ApiState {
  /** Utente con una sessione valida; null = non autenticato (GET /api/auth/me → 401). */
  user: CurrentUser | null;
  sets: UserSetListItem[];
  projects: PlaygroundProjectListItem[];
  project: PlaygroundProject;
  /** Richieste ricevute (metodo, percorso e query, corpo). */
  requests: { method: string; url: URL; body: unknown }[];
}

/**
 * Simula l'API nella pagina. Ogni chiamata viene registrata in {@link ApiState.requests};
 * le chiamate non previste rispondono 404 come farebbe l'API.
 */
export async function mockApi(page: Page, overrides: Partial<ApiState> = {}): Promise<ApiState> {
  const state: ApiState = {
    user,
    sets: [setItem()],
    projects: [projectItem()],
    project: project(),
    requests: [],
    ...overrides,
  };

  await page.route('**/api/**', async (route) => {
    const request = route.request();
    const url = new URL(request.url());
    const body = request.postData() ? request.postDataJSON() : null;
    state.requests.push({ method: request.method(), url, body });
    // Long-poll dei lavori: come l'API, risponde solo quando qualcosa cambia (qui mai).
    if (url.pathname === '/api/playground/jobs' && url.searchParams.has('after')) return;
    await respond(route, request.method(), url.pathname, body, state);
  });

  return state;
}

async function respond(route: Route, method: string, path: string, body: unknown, state: ApiState): Promise<void> {
  const json = (data: unknown, status = 200) => route.fulfill({ status, json: data });
  const problem = (status: number, detail: string) =>
    route.fulfill({ status, contentType: 'application/problem+json', json: { status, title: 'Errore', detail } });

  switch (`${method} ${path}`) {
    case 'GET /api/auth/me':
      return state.user ? json(state.user) : problem(401, 'Non autenticato.');
    case 'POST /api/auth/login': {
      const { email, password } = body as { email: string; password: string };
      if (password !== 'Password1!') return problem(401, 'Email o password non corretti.');
      state.user = { ...user, email };
      return json(state.user);
    }
    case 'POST /api/auth/logout':
      state.user = null;
      return route.fulfill({ status: 204 });
    case 'GET /api/dashboard':
      return json(dashboard);
    case 'GET /api/sets':
      return json(setList(state.sets));
    case 'GET /api/playground/projects':
      return json({ items: state.projects, totalCount: state.projects.length, page: 1, pageSize: 24 } satisfies PlaygroundProjectList);
    case `GET /api/playground/projects/${state.project.id}`:
      return json(state.project);
    case 'GET /api/playground/jobs':
      return json({ items: [], version: 'v0' });
    case `POST /api/playground/projects/${state.project.id}/messages`: {
      const { content } = body as { content: string };
      const now = new Date().toISOString();
      state.project = {
        ...state.project,
        messages: [...state.project.messages, { id: `m${state.project.messages.length + 1}`, role: 'user', content, createdAtUtc: now }],
        job: { kind: 'reply', state: 'queued', error: null, requestedAtUtc: now, jobsAhead: 0 },
      };
      return json(state.project, 202);
    }
    default:
      return problem(404, 'Risorsa non trovata.');
  }
}
