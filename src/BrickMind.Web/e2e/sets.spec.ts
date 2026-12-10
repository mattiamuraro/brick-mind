import { expect, test } from '@playwright/test';

import { mockApi, setItem } from './support/api';

test('i filtri finiscono nella query string e nella richiesta all\'API', async ({ page }) => {
  const api = await mockApi(page, { sets: [setItem(), setItem({ id: 'a2', setNumber: '10497-1', name: 'Galaxy Explorer' })] });

  await page.goto('/sets');
  await expect(page.getByText('Millennium Falcon')).toBeVisible();
  await expect(page.getByText('Galaxy Explorer')).toBeVisible();

  await page.getByLabel('Nome').fill('falcon');

  await expect(page).toHaveURL(/name=falcon/);
  await expect
    .poll(() => api.requests.some((r) => r.url.pathname === '/api/sets' && r.url.searchParams.get('name') === 'falcon'))
    .toBe(true);
});

test('la modalità di visualizzazione resta dopo il ricaricamento', async ({ page }) => {
  await mockApi(page);

  await page.goto('/sets');
  const toggle = page.getByRole('group', { name: 'Modalità di visualizzazione' });
  await toggle.getByRole('button', { name: /griglia/i }).click();
  await page.reload();

  await expect(toggle.getByRole('button', { name: /griglia/i })).toHaveAttribute('aria-pressed', 'true');
});
