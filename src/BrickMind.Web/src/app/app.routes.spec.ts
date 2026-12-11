import { Type } from '@angular/core';
import { Route } from '@angular/router';

import { PartDetail } from './features/parts/part-detail/part-detail';
import { PartList } from './features/parts/part-list/part-list';
import { PARTS_ROUTES } from './features/parts/parts.routes';
import { PLAYGROUND_ROUTES } from './features/playground/playground.routes';
import { NewProject } from './features/playground/new-project/new-project';
import { ProjectList } from './features/playground/project-list/project-list';
import { ProjectWorkspace } from './features/playground/project-workspace/project-workspace';
import { SetDetail } from './features/sets/set-detail/set-detail';
import { SetList } from './features/sets/set-list/set-list';
import { SETS_ROUTES } from './features/sets/sets.routes';
import { routes } from './app.routes';

async function componentOf(feature: Route[], path: string): Promise<Type<unknown> | undefined> {
  const route = feature.find((r) => r.path === path);
  return (await route?.loadComponent?.()) as Type<unknown> | undefined;
}

describe('routes', () => {
  it('monta le aree dei set, dei pezzi e del playground con loadChildren', async () => {
    const children = routes.find((r) => r.path === '')?.children ?? [];
    const sets = children.find((r) => r.path === 'sets');
    const parts = children.find((r) => r.path === 'parts');
    const playground = children.find((r) => r.path === 'playground');

    expect(await sets?.loadChildren?.()).toBe(SETS_ROUTES);
    expect(await parts?.loadChildren?.()).toBe(PARTS_ROUTES);
    expect(await playground?.loadChildren?.()).toBe(PLAYGROUND_ROUTES);
  });

  it('pagine dei pezzi', async () => {
    expect(await componentOf(PARTS_ROUTES, '')).toBe(PartList);
    expect(await componentOf(PARTS_ROUTES, ':partNumber')).toBe(PartDetail);
  });

  it('pagine dei set', async () => {
    expect(await componentOf(SETS_ROUTES, '')).toBe(SetList);
    expect(await componentOf(SETS_ROUTES, 'new')).toBe(SetDetail);
    expect(await componentOf(SETS_ROUTES, ':id')).toBe(SetDetail);
  });

  it('pagine del playground', async () => {
    expect(await componentOf(PLAYGROUND_ROUTES, '')).toBe(ProjectList);
    expect(await componentOf(PLAYGROUND_ROUTES, 'new')).toBe(NewProject);
    expect(await componentOf(PLAYGROUND_ROUTES, ':id')).toBe(ProjectWorkspace);
  });
});
