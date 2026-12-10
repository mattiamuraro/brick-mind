import AxeBuilder from '@axe-core/playwright';
import { expect, test } from '@playwright/test';

import { mockApi } from './support/api';

const pages = [
  { name: 'login', path: '/login', ready: 'Accedi a BrickMind', authenticated: false },
  { name: 'registrazione', path: '/register', ready: null, authenticated: false },
  { name: 'home', path: '/home', ready: 'Benvenuto, Mario!', authenticated: true },
  { name: 'set', path: '/sets', ready: 'I miei set', authenticated: true },
  { name: 'nuovo set', path: '/sets/new', ready: null, authenticated: true },
  { name: 'playground', path: '/playground', ready: 'Playground', authenticated: true },
  { name: 'nuovo progetto', path: '/playground/new', ready: null, authenticated: true },
  { name: 'progetto', path: '/playground/p1', ready: 'Faro sulla scogliera', authenticated: true },
];

for (const { name, path, ready, authenticated } of pages) {
  test(`accessibilità: ${name}`, async ({ page }) => {
    await mockApi(page, authenticated ? {} : { user: null });

    await page.goto(path);
    const heading = page.getByRole('heading', { level: 1, ...(ready ? { name: ready } : {}) });
    await expect(heading.first()).toBeVisible();

    const results = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze();
    const violations = results.violations.map((v) => ({
      rule: v.id,
      impact: v.impact,
      targets: v.nodes.map((n) => n.target.join(' ')),
    }));

    expect(violations).toEqual([]);
  });
}
