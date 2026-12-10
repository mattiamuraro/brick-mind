import { expect, test } from '@playwright/test';

import { mockApi } from './support/api';

test('dal Playground si apre un progetto e si scrive al portale', async ({ page }) => {
  const api = await mockApi(page);

  await page.goto('/playground');
  await page.getByRole('link', { name: /Faro sulla scogliera/ }).click();

  await expect(page).toHaveURL(/\/playground\/p1$/);
  const log = page.getByRole('log', { name: 'Conversazione con il portale' });
  await expect(log).toContainText('Quanto dovrebbe essere alto?');

  await page.getByLabel('Messaggio per il portale').fill('Alto circa 30 cm');
  await page.getByRole('button', { name: 'Invia' }).click();

  await expect(log).toContainText('Alto circa 30 cm');
  await expect(log).toContainText('Il portale ti risponde tra un attimo');
  expect(api.requests.find((r) => r.method === 'POST' && r.url.pathname.endsWith('/messages'))?.body).toEqual({
    content: 'Alto circa 30 cm',
  });
});
