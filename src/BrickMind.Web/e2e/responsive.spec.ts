import { expect, Page, test } from '@playwright/test';

import { mockApi, projectItem, setItem } from './support/api';

const viewports = [
  { name: 'telefono', width: 360, height: 740 },
  { name: 'tablet', width: 768, height: 1024 },
  { name: 'desktop', width: 1440, height: 900 },
];

const pages = [
  { path: '/login', heading: 'Accedi a BrickMind', authenticated: false },
  { path: '/register', heading: 'Crea il tuo account', authenticated: false },
  { path: '/home', heading: 'Benvenuto, Mario!', authenticated: true },
  { path: '/sets', heading: 'I miei set', authenticated: true },
  { path: '/sets/new', heading: 'Registra un set', authenticated: true },
  { path: '/playground', heading: 'Playground', authenticated: true },
  { path: '/playground/new', heading: null, authenticated: true },
  { path: '/playground/p1', heading: 'Faro sulla scogliera', authenticated: true },
];

/** Larghezza del contenuto oltre quella dello schermo: deve essere zero (niente scorrimento orizzontale). */
const horizontalOverflow = (page: Page) =>
  page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);

for (const viewport of viewports) {
  for (const { path, heading, authenticated } of pages) {
    test(`${path} non scorre in orizzontale (${viewport.name})`, async ({ page }) => {
      await page.setViewportSize(viewport);
      await mockApi(
        page,
        authenticated
          ? {
              sets: [setItem(), setItem({ id: 'a2', setNumber: '10497-1', name: 'Galaxy Explorer', quantity: 2 })],
              projects: [projectItem(), projectItem({ id: 'p2', title: 'Castello con ponte levatoio', status: 'draft' })],
            }
          : { user: null },
      );

      await page.goto(path);
      await expect(page.getByRole('heading', { level: 1, ...(heading ? { name: heading } : {}) }).first()).toBeVisible();

      expect(await horizontalOverflow(page)).toBeLessThanOrEqual(0);
    });
  }
}

test.describe('telefono', () => {
  test.use({ viewport: { width: 375, height: 800 } });

  test('la navigazione è in un menu che si apre e si chiude', async ({ page }) => {
    await mockApi(page);
    await page.goto('/home');

    const nav = page.getByRole('navigation', { name: 'Navigazione principale' });
    const menu = page.getByRole('button', { name: 'Menu' });
    await expect(nav).toBeHidden();
    await expect(menu).toHaveAttribute('aria-expanded', 'false');

    await menu.click();
    await expect(nav).toBeVisible();
    await nav.getByRole('link', { name: 'I miei set' }).click();

    await expect(page).toHaveURL(/\/sets/);
    await expect(nav).toBeHidden();

    await menu.click();
    await page.keyboard.press('Escape');
    await expect(nav).toBeHidden();
    await expect(menu).toBeFocused();
  });

  test('i filtri sono raccolti dietro un pulsante', async ({ page }) => {
    await mockApi(page);
    await page.goto('/sets');

    const name = page.getByLabel('Nome');
    await expect(name).toBeHidden();

    await page.getByRole('button', { name: /Filtri e ordinamento/ }).click();
    await expect(name).toBeVisible();
  });
});

test('su desktop navigazione e filtri sono sempre visibili', async ({ page }) => {
  await page.setViewportSize({ width: 1280, height: 900 });
  await mockApi(page);
  await page.goto('/sets');

  await expect(page.getByRole('navigation', { name: 'Navigazione principale' })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Menu' })).toBeHidden();
  await expect(page.getByLabel('Nome')).toBeVisible();
});
