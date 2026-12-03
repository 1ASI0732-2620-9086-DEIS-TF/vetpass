import { expect, test } from '@playwright/test';

export const API = process.env.VETPASS_API_URL ?? 'http://127.0.0.1:5199/api/v1';
export const STAFF = {
  email: 'andrea.quispe@vetsanmiguel.pe',
  password: process.env.VETPASS_DEMO_PASSWORD ?? 'VetPass.2026'
};

/** Fecha de hoy en Lima, como la ve la clínica: [ISO, dd/mm/aaaa]. */
export function today(offsetYears = 0, offsetDays = 0) {
  const lima = new Date(new Date().toLocaleString('en-US', { timeZone: 'America/Lima' }));
  lima.setFullYear(lima.getFullYear() + offsetYears);
  lima.setDate(lima.getDate() + offsetDays);
  const [d, m, y] = [lima.getDate(), lima.getMonth() + 1, lima.getFullYear()].map((n) => String(n).padStart(2, '0'));
  return { iso: `${y}-${m}-${d}`, text: `${d}/${m}/${y}` };
}

/** Un DNI que no existe todavía, para que cada ejecución registre su propio cliente. */
export const freshDni = () => String(70_000_000 + Math.floor(Math.random() * 9_999_999));

export async function signIn(page) {
  await page.addInitScript(() => localStorage.setItem('vetpass.idioma', 'es'));
  await page.goto('/acceso');
  await page.locator('#email').fill(STAFF.email);
  await page.locator('#password').fill(STAFF.password);
  await page.getByRole('button', { name: 'Ingresar' }).click();
  await expect(page.getByRole('heading', { name: 'Pacientes' })).toBeVisible();
}

/** Cabeceras con la sesión del personal, para preparar o revisar datos por la API. */
export async function staffHeaders(request) {
  const session = await (await request.post(`${API}/authentication/sign-in`, { data: STAFF })).json();
  return { Authorization: `Bearer ${session.accessToken}` };
}

/**
 * Un cliente nuevo, con correo, sorteado en la condición pedida de EXP01. El
 * sorteo es un hash del cliente: se crean clientes hasta que uno cae en ella
 * (la mitad lo hace, de modo que bastan pocos intentos).
 */
export async function clientInExp01(request, condition) {
  const headers = await staffHeaders(request);
  for (let attempt = 0; attempt < 30; attempt++) {
    const { client } = await createClientWithPet(request, { email: `client.${freshDni()}@vetpass.test` });
    const assignment = await (await request.post(`${API}/experiments/EXP01/assignment`, {
      headers, data: { clientId: client.id }
    })).json();
    if (assignment.condition === condition) return client;
  }
  throw new Error(`Ningún cliente cayó en la condición ${condition} de EXP01.`);
}

/** Prepara datos por la API: un cliente nuevo y, si se pide, su mascota. */
export async function createClientWithPet(request, { pet, birthDate, email = null } = {}) {
  const headers = await staffHeaders(request);
  const name = `Cliente ${freshDni()}`;

  const client = await (await request.post(`${API}/clients`, {
    headers, data: { fullName: name, documentType: 'Dni', documentNumber: freshDni(), phoneNumber: '912345678', email }
  })).json();

  if (!pet) return { client };
  const created = await (await request.post(`${API}/pets`, {
    headers, data: { clientId: client.id, name: pet, species: 'Canine', breed: 'Mestizo', sex: 'Female', birthDate }
  })).json();
  return { client, pet: created };
}

export const row = (page, text) => page.locator('.p-datatable-tbody tr', { hasText: text }).first();

/**
 * Adjunta una captura al reporte de Playwright. El CI publica el reporte como
 * artefacto: son las evidencias de la sección 8.3.3 del informe, tomadas del
 * sistema completo funcionando.
 */
export async function evidence(page, name) {
  await test.info().attach(name, { body: await page.screenshot(), contentType: 'image/png' });
}
