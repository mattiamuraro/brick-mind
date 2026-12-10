import { registerLocaleData } from '@angular/common';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import localeIt from '@angular/common/locales/it';
import { LOCALE_ID } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';

import { PlaygroundJobs } from '../playground-jobs';
import { fakePlaygroundJobs, projectList, projectListItem } from '../testing';
import { PROJECT_VIEW_MODE_STORAGE_KEY, ProjectList } from './project-list';

const DEBOUNCE_WAIT_MS = 350;
const wait = (ms: number) => new Promise((resolve) => setTimeout(resolve, ms));

describe('ProjectList', () => {
  let fixture: ComponentFixture<ProjectList>;
  let http: HttpTestingController;
  let element: HTMLElement;
  let jobs: ReturnType<typeof fakePlaygroundJobs>;

  beforeEach(() => {
    registerLocaleData(localeIt);
    localStorage.removeItem(PROJECT_VIEW_MODE_STORAGE_KEY);
    jobs = fakePlaygroundJobs();

    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: LOCALE_ID, useValue: 'it' },
        { provide: PlaygroundJobs, useValue: jobs },
      ],
    });
    vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);

    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(ProjectList);
    element = fixture.nativeElement;
    fixture.detectChanges();
  });

  afterEach(() => http.verify());

  const expectList = (): TestRequest => http.expectOne((req) => req.url === '/api/playground/projects');

  const defaultItems = () => [
    projectListItem(),
    projectListItem({
      id: 'p2',
      title: 'Astronave',
      status: 'completed',
      buildVersion: 2,
      partCount: 1200,
      coverColorRgb: null,
      useOwnedPartsOnly: true,
    }),
  ];

  const flushList = async (request: TestRequest, items = defaultItems()) => {
    request.flush(projectList(items));
    await fixture.whenStable();
  };

  it('carica la prima pagina ordinata per ultima modifica', async () => {
    const request = expectList();

    expect(request.request.params.get('sort')).toBe('-updated');
    expect(request.request.params.get('page')).toBe('1');
    expect(request.request.params.get('pageSize')).toBe('24');
    expect(request.request.params.has('status')).toBe(false);

    await flushList(request);
  });

  it('di default mostra la griglia con copertina colorata, stato e link al progetto', async () => {
    await flushList(expectList());

    const cards = element.querySelectorAll<HTMLAnchorElement>('.projects-grid .project-card');
    expect(cards.length).toBe(2);
    expect(cards[0].getAttribute('href')).toBe('/playground/p1');
    expect(cards[0].querySelector<HTMLElement>('.card-cover')!.style.background).toContain('rgb(201, 26, 9)');
    expect(cards[0].textContent).toContain('~350 pezzi');
    expect(cards[1].textContent).toContain('1.200 pezzi');
    expect(cards[1].textContent).not.toContain('~');
    expect(cards[1].textContent).toContain('Completo');
    expect(cards[1].textContent).toContain('Solo i miei pezzi');
    expect(element.querySelector('[role="status"]')?.textContent).toContain('2 progetti');
  });

  it("i progetti completi mostrano il modello finito, con ripiego sul colore se l'immagine manca", async () => {
    await flushList(expectList());

    const cards = element.querySelectorAll<HTMLAnchorElement>('.projects-grid .project-card');
    expect(cards[0].querySelector('img')).toBeNull();
    expect(cards[0].querySelector('.studs')).not.toBeNull();
    const render = cards[1].querySelector<HTMLImageElement>('img.render')!;
    expect(render.getAttribute('src')).toBe('/api/playground/projects/p2/build/image?v=2');
    expect(render.alt).toBe('');

    render.dispatchEvent(new Event('error'));
    await fixture.whenStable();

    expect(cards[1].querySelector('img')).toBeNull();
    expect(cards[1].querySelector('.studs')).not.toBeNull();
  });

  it("i progetti non completi con un'anteprima la usano come copertina", async () => {
    await flushList(expectList(), [projectListItem({ previewVersion: 3, useOwnedPartsOnly: true })]);

    const render = element.querySelector<HTMLImageElement>('.projects-grid img.render')!;
    expect(render.getAttribute('src')).toBe('/api/playground/projects/p1/preview/image?v=3&owned=1');
  });

  it('passa all\'elenco e ricorda la scelta', async () => {
    await flushList(expectList());

    const listButton = Array.from(element.querySelectorAll<HTMLButtonElement>('.view-toggle button')).find((b) =>
      b.textContent?.includes('Elenco'),
    )!;
    listButton.click();
    await fixture.whenStable();

    expect(listButton.getAttribute('aria-pressed')).toBe('true');
    expect(element.querySelector('.projects-grid')).toBeNull();
    const rows = element.querySelectorAll('tbody tr');
    expect(rows.length).toBe(2);
    expect(rows[0].querySelector('a')?.getAttribute('href')).toBe('/playground/p1');
    expect(localStorage.getItem(PROJECT_VIEW_MODE_STORAGE_KEY)).toBe('list');
  });

  it('invia i filtri al server', async () => {
    await flushList(expectList());

    const title = element.querySelector<HTMLInputElement>('#filter-title')!;
    title.value = 'faro';
    title.dispatchEvent(new Event('input'));
    element.querySelector<HTMLInputElement>('input[value="completed"]')!.click();
    await wait(DEBOUNCE_WAIT_MS);
    TestBed.tick();

    const request = expectList();
    expect(request.request.params.get('title')).toBe('faro');
    expect(request.request.params.get('status')).toBe('completed');
    await flushList(request, []);

    expect(element.textContent).toContain('Nessun progetto corrisponde ai filtri');
  });

  it('nessun progetto: invita a crearne uno', async () => {
    await flushList(expectList(), []);

    expect(element.querySelector('.empty-state a')?.getAttribute('href')).toBe('/playground/new');
  });

  it('pagina successiva', async () => {
    expectList().flush(projectList([projectListItem()], { totalCount: 30 }));
    await fixture.whenStable();

    expect(element.textContent).toContain('Pagina 1 di 2');
    Array.from(element.querySelectorAll<HTMLButtonElement>('.pagination button'))
      .find((b) => b.textContent?.includes('Successiva'))!
      .click();
    TestBed.tick();

    const next = expectList();
    expect(next.request.params.get('page')).toBe('2');
    next.flush(projectList([projectListItem()], { totalCount: 30, page: 2 }));
  });

  it('mostra un errore e consente di riprovare', async () => {
    expectList().flush(null, { status: 500, statusText: 'Error' });
    await fixture.whenStable();

    expect(element.querySelector('[role="alert"]')?.textContent).toContain('Impossibile caricare');
    element.querySelector<HTMLButtonElement>('.results button')!.click();
    TestBed.tick();
    await flushList(expectList());

    expect(element.querySelectorAll('.project-card').length).toBe(2);
  });

  it('si aggiorna quando un lavoro del portale cambia stato', async () => {
    await flushList(expectList(), [projectListItem({ job: { kind: 'build', state: 'running' } })]);
    expect(element.querySelector('.badge')?.textContent).toBe('In generazione');

    jobs.bump('p1');
    TestBed.tick();
    await flushList(expectList(), [projectListItem({ status: 'completed' })]);

    expect(element.querySelector('.badge')?.textContent).toBe('Completo');
  });

  it('filtra i progetti in lavorazione e quelli da riprovare', async () => {
    await flushList(expectList());

    element.querySelector<HTMLInputElement>('input[value="failed"]')!.click();
    await wait(DEBOUNCE_WAIT_MS);
    fixture.detectChanges();

    const request = expectList();
    expect(request.request.params.get('status')).toBe('failed');
    await flushList(request, []);
  });
});
