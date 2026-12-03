import { test, expect } from '@playwright/test';

test.beforeEach(async ({ page }, testInfo) => {
  // Los títulos de estas pruebas son los de la condición de control de EXP05,
  // que se sortea en cada navegador: se fija, salvo en la prueba del sorteo.
  if (!testInfo.tags.includes('@sorteo')) {
    await page.addInitScript(() => localStorage.setItem('vetpass.exp05', 'control'));
  }
  await page.goto('/');
});

test('presenta la propuesta de valor (US01)', async ({ page }) => {
  await expect(page.getByRole('heading', { level: 1, name: 'La cartilla de vacunación que no se pierde' })).toBeVisible();
  await expect(page.locator('#problema h2')).toBeVisible();
  await expect(page.locator('#como-funciona h2')).toBeVisible();
});

test('lleva a la información para clínicas (US02)', async ({ page }) => {
  await page.getByRole('link', { name: 'Para clínicas' }).first().click();

  await expect(page).toHaveURL(/#clinicas$/);
  await expect(page.getByRole('heading', { name: 'El expediente completo, apenas entra el paciente' })).toBeInViewport();
});

test('da acceso a la aplicación web (US03)', async ({ page }) => {
  await expect(page.getByRole('link', { name: 'Ingresar' })).toHaveAttribute('href', /^http:\/\/localhost:5173/);
});

test('cambia el idioma a inglés', async ({ page }) => {
  await page.getByRole('button', { name: 'EN', exact: true }).click();

  await expect(page.getByRole('heading', { level: 1, name: 'The vaccination card that never gets lost' })).toBeVisible();
  await expect(page.locator('html')).toHaveAttribute('lang', /^en/);
});

test.describe('EXP05: prueba A/B del título (US23)', () => {
  const conVariante = (page, variante) =>
    page.addInitScript((v) => localStorage.setItem('vetpass.exp05', v), variante);

  test('la condición experimental muestra el título para clínicas, también en inglés', async ({ page }) => {
    await conVariante(page, 'treatment');
    await page.goto('/');

    await expect(page.getByRole('heading', { level: 1 }))
      .toHaveText('Los antecedentes de cada paciente, en segundos y sin buscar en cuadernos');
    // Evidencia de la sección 8.3.3.2 del informe, publicada en el reporte de Playwright.
    await test.info().attach('8.3.3.2-us23-titulo-clinicas', { body: await page.screenshot(), contentType: 'image/png' });
    await page.getByRole('button', { name: 'EN', exact: true }).click();
    await expect(page.getByRole('heading', { level: 1 })).toContainText('Every patient');
  });

  test('la visita conserva su condición al volver', { tag: '@sorteo' }, async ({ page }) => {
    const titulo = await page.getByRole('heading', { level: 1 }).innerText();
    const variante = await page.evaluate(() => localStorage.getItem('vetpass.exp05'));

    await page.reload();

    expect(['control', 'treatment']).toContain(variante);
    await expect(page.getByRole('heading', { level: 1 })).toHaveText(titulo);
  });

  test('registra la visita y el clic en «Solicitar una demostración» con su variante', async ({ page }) => {
    await conVariante(page, 'control');
    const evento = (nombre) => page.waitForRequest((request) =>
      request.url().endsWith('/events') && request.postDataJSON()?.name === nombre);

    const visita = evento('landing_viewed');
    await page.goto('/');
    expect((await visita).postDataJSON()).toMatchObject({ properties: { variant: 'control' } });

    const clic = evento('landing_cta_clicked');
    await page.locator('.hero').getByRole('link', { name: 'Solicitar una demostración' }).click();
    const enviado = (await clic).postDataJSON();
    expect(enviado).toMatchObject({ properties: { variant: 'control' } });
    expect(enviado.visitorId).toMatch(/^[0-9a-f-]{36}$/);
  });
});
