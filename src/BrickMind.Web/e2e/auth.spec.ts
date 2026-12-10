import { expect, test } from '@playwright/test';

import { mockApi } from './support/api';

test('senza sessione porta al login e poi alla pagina richiesta', async ({ page }) => {
  const api = await mockApi(page, { user: null });

  await page.goto('/sets');
  await expect(page).toHaveURL(/\/login\?returnUrl=%2Fsets/);

  await page.getByLabel('Email').fill('mario@example.com');
  await page.getByLabel('Password').fill('sbagliata');
  await page.getByRole('button', { name: 'Accedi' }).click();
  await expect(page.getByRole('alert')).toContainText('Email o password non corretti');

  await page.getByLabel('Password').fill('Password1!');
  await page.getByRole('button', { name: 'Accedi' }).click();

  await expect(page).toHaveURL(/\/sets$/);
  await expect(page.getByRole('heading', { level: 1, name: 'I miei set' })).toBeVisible();
  expect(api.requests.findLast((r) => r.url.pathname === '/api/auth/login')?.body).toMatchObject({
    email: 'mario@example.com',
    password: 'Password1!',
  });
});

test('un indirizzo di ritorno esterno viene ignorato', async ({ page }) => {
  await mockApi(page, { user: null });

  await page.goto('/login?returnUrl=https%3A%2F%2Fevil.example');
  await page.getByLabel('Email').fill('mario@example.com');
  await page.getByLabel('Password').fill('Password1!');
  await page.getByRole('button', { name: 'Accedi' }).click();

  await expect(page).toHaveURL(/\/home$/);
});

test('esci torna al login', async ({ page }) => {
  await mockApi(page);

  await page.goto('/home');
  await expect(page.getByRole('heading', { level: 1, name: 'Benvenuto, Mario!' })).toBeVisible();
  await page.getByRole('button', { name: 'Esci' }).click();

  await expect(page).toHaveURL(/\/login/);
});
