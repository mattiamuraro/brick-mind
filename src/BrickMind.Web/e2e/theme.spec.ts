import { expect, test } from '@playwright/test';

import { mockApi } from './support/api';

test('senza una scelta segue il tema del sistema', async ({ page }) => {
  await page.emulateMedia({ colorScheme: 'dark' });
  await mockApi(page, { user: null });

  await page.goto('/login');

  await expect(page.getByRole('button', { name: 'Passa al tema chiaro' })).toBeVisible();
  await expect(page.locator('html')).not.toHaveAttribute('data-theme');
});

test('la scelta del tema resta dopo il ricaricamento e tra login e area riservata', async ({ page }) => {
  await page.emulateMedia({ colorScheme: 'light' });
  await mockApi(page);

  await page.goto('/home');
  await page.getByRole('button', { name: 'Passa al tema scuro' }).click();

  const html = page.locator('html');
  await expect(html).toHaveAttribute('data-theme', 'dark');
  const background = () => page.evaluate(() => getComputedStyle(document.body).backgroundColor);
  expect(await background()).toBe('rgb(18, 18, 18)');

  await page.reload();
  await expect(html).toHaveAttribute('data-theme', 'dark');
  await expect(page.getByRole('button', { name: 'Passa al tema chiaro' })).toBeVisible();

  await page.getByRole('button', { name: 'Esci' }).click();
  await expect(page).toHaveURL(/\/login/);
  await expect(html).toHaveAttribute('data-theme', 'dark');
});

test('la scelta esplicita vince sul tema del sistema', async ({ page }) => {
  await page.emulateMedia({ colorScheme: 'dark' });
  await mockApi(page, { user: null });
  await page.goto('/login');

  await page.getByRole('button', { name: 'Passa al tema chiaro' }).click();
  await page.reload();

  await expect(page.locator('html')).toHaveAttribute('data-theme', 'light');
  expect(await page.evaluate(() => getComputedStyle(document.body).backgroundColor)).toBe('rgb(246, 246, 244)');
});
