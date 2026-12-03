import { test, expect } from '@playwright/test';
import { API, signIn, today, freshDni, createClientWithPet, clientInExp01, staffHeaders, row, evidence } from './support';

test.beforeEach(async ({ page }) => signIn(page));

test('el personal ve los pacientes con su estado y su edad @mobile', async ({ page }) => {
  await expect(row(page, 'Rocky')).toContainText('Pendiente');
  await expect(row(page, 'Simón')).toContainText('Vencida');
  await expect(row(page, 'Kiara')).toContainText('Al día');
  await expect(row(page, 'Rocky')).toContainText(/2 meses, \d+ días?/);
});

test('registra un cliente y una mascota adulta: su cartilla empieza hoy', async ({ page }) => {
  await page.getByRole('button', { name: 'Registrar mascota' }).first().click();
  await page.getByText('Cliente nuevo').click();
  await page.locator('#c-name').fill('Lucía Paredes');
  await page.locator('#c-document').fill(freshDni());
  await page.locator('#c-phone').fill('923 456 789');
  await page.locator('#m-name').fill('Max');
  await page.locator('#m-birth').fill(today(-4).text);
  await page.locator('#m-birth').press('Escape');
  await page.getByRole('button', { name: 'Guardar paciente' }).click();

  await expect(page.getByText('Esquema de vacunación')).toBeVisible();
  await expect(row(page, 'Quíntuple · 1.ª dosis')).toContainText(`Esperada: ${today().text}`);
  await expect(row(page, 'Antirrábica · 1.ª dosis')).toContainText(`Esperada: ${today().text}`);
  await expect(row(page, 'Quíntuple · 2.ª dosis')).toContainText('Primero, la Quíntuple · 1.ª dosis');
});

test('bloquea las dosis que el esquema no admite', async ({ page }) => {
  await row(page, 'Rocky').click();

  await expect(row(page, 'Quíntuple · 3.ª dosis')).toContainText('Primero, la Quíntuple · 2.ª dosis');
  await row(page, 'Antirrábica · 1.ª dosis').getByRole('button', { name: 'Registrar dosis' }).click();
  await expect(page.getByRole('dialog')).toContainText('no puede registrarse');
  await page.locator('#d-batch').fill('R-1300');
  await expect(page.getByRole('dialog').getByRole('button', { name: 'Registrar dosis' })).toBeDisabled();
});

test('registra una dosis válida', async ({ page, request }) => {
  const { pet } = await createClientWithPet(request, { pet: 'Nube', birthDate: today(0, -42).iso });
  await page.goto(`/pacientes/${pet.id}`);

  await row(page, 'Quíntuple · 1.ª dosis').getByRole('button', { name: 'Registrar dosis' }).click();
  await expect(page.getByRole('dialog')).toContainText('Cumple la edad mínima');
  await page.locator('#d-batch').fill('A-4521');
  await page.getByRole('dialog').getByRole('button', { name: 'Registrar dosis' }).click();

  await expect(row(page, 'Quíntuple · 1.ª dosis')).toContainText('Aplicada');
  await expect(row(page, 'Quíntuple · 1.ª dosis')).toContainText('A-4521');
});

test('registra una atención con receta y la muestra en el historial', async ({ page, request }) => {
  const { pet } = await createClientWithPet(request, { pet: 'Luna', birthDate: today(-1).iso });
  await page.goto(`/pacientes/${pet.id}`);

  await page.getByRole('tab', { name: 'Historial' }).click();
  await page.getByRole('button', { name: 'Nueva atención' }).click();
  await page.locator('#a-reason').fill('Control anual');
  await page.locator('#a-diagnosis').fill('Paciente sano');
  await page.getByRole('button', { name: 'Agregar medicamento' }).click();
  await page.getByRole('textbox', { name: 'Medicamento', exact: true }).last().fill('Praziquantel 50 mg');
  await page.getByRole('textbox', { name: 'Dosificación', exact: true }).last().fill('Una tableta');
  await page.getByRole('textbox', { name: 'Duración', exact: true }).last().fill('Dosis única');
  await page.getByRole('button', { name: 'Guardar atención' }).click();
  await page.getByRole('tab', { name: 'Historial' }).click();

  await expect(page.getByText('Control anual')).toBeVisible();
  await expect(page.getByText('Con receta')).toBeVisible();
});

test('un documento repetido ofrece usar al cliente existente', async ({ page }) => {
  await page.goto('/pacientes/nuevo');
  await page.getByText('Cliente nuevo').click();
  await page.locator('#c-name').fill('Valeria C.');
  await page.locator('#c-document').fill('45879123');
  await page.locator('#c-phone').fill('987 111 222');
  await page.locator('#m-name').fill('Nube');
  await page.locator('#m-birth').fill(today(-1).text);
  await page.locator('#m-birth').press('Escape');
  await page.getByRole('button', { name: 'Guardar paciente' }).click();

  await expect(page.getByText('Este documento ya pertenece a Valeria Campos')).toBeVisible();
  await page.getByRole('button', { name: 'Usar este cliente' }).click();
  await expect(page.getByText('Valeria Campos · DNI 45879123')).toBeVisible();
});

test('da acceso a la app móvil y restablece la contraseña', async ({ page, request }) => {
  const email = `client.${freshDni()}@vetpass.test`;
  const { client } = await createClientWithPet(request, { email });
  await page.goto('/clientes');

  await row(page, client.fullName).getByRole('button', { name: 'Dar acceso' }).click();
  await page.getByRole('button', { name: 'Crear cuenta' }).click();
  const first = await page.locator('.password__value').innerText();
  expect(first).toHaveLength(12);
  await page.getByRole('button', { name: 'Cerrar' }).click();

  await row(page, client.fullName).getByRole('button', { name: 'Restablecer' }).click();
  await page.getByRole('button', { name: 'Restablecer contraseña' }).click();
  const second = await page.locator('.password__value').innerText();
  expect(second).toHaveLength(12);
  expect(second).not.toBe(first);
});

test('en la condición experimental de EXP01 ofrece la invitación impresa, sin la contraseña', async ({ page, request }) => {
  const client = await clientInExp01(request, 'treatment');
  await page.goto('/clientes');

  await row(page, client.fullName).getByRole('button', { name: 'Dar acceso' }).click();
  await page.getByRole('button', { name: 'Crear cuenta' }).click();
  const password = await page.locator('.password__value').innerText();

  await expect(page.getByRole('button', { name: 'Imprimir invitación' })).toBeVisible();
  const invitation = page.locator('.vp-invitation');
  await expect(invitation).toContainText(client.email);
  await expect(invitation).not.toContainText(password);
  await expect(invitation.locator('img')).toHaveAttribute('src', /^data:image\/png/);
  await evidence(page, '8.3.3.3-us19-dar-acceso');

  // Lo que sale en el papel: solo la tarjeta.
  await page.emulateMedia({ media: 'print' });
  await page.evaluate(() => document.body.classList.add('vp-printing'));
  await expect(invitation).toBeVisible();
  await evidence(page, '8.3.3.3-us19-invitacion-impresa');
});

test('en la condición de control de EXP01 no ofrece la invitación', async ({ page, request }) => {
  const client = await clientInExp01(request, 'control');
  await page.goto('/clientes');

  await row(page, client.fullName).getByRole('button', { name: 'Dar acceso' }).click();
  await page.getByRole('button', { name: 'Crear cuenta' }).click();

  await expect(page.locator('.password__value')).toBeVisible();
  await expect(page.getByRole('button', { name: 'Imprimir invitación' })).toHaveCount(0);
});

test('las plantillas de motivos frecuentes completan la atención y se pueden editar', async ({ page, request }) => {
  const { pet } = await createClientWithPet(request, { pet: 'Toby', birthDate: today(-2).iso });
  const templates = page.getByRole('region', { name: 'Motivos frecuentes' });

  // EXP03 alterna las condiciones en cada atención guardada: si la primera es
  // de control, la siguiente ofrece las plantillas.
  if (await openVisitForm(page, pet.id) === 'control') {
    await expect(templates).toHaveCount(0);
    await page.locator('#a-reason').fill('Consulta general');
    await page.locator('#a-diagnosis').fill('Paciente sano');
    await page.getByRole('button', { name: 'Guardar atención' }).click();
    await expect(page).toHaveURL(new RegExp(`/pacientes/${pet.id}$`));
    await openVisitForm(page, pet.id);
  }

  await templates.getByRole('button', { name: 'Control anual' }).click();
  await expect(page.locator('#a-reason')).toHaveValue('Control anual');
  await evidence(page, '8.3.3.3-us22-plantillas');
  await page.locator('#a-diagnosis').fill('Paciente sano. Condición corporal 5/9.');
  await page.getByRole('button', { name: 'Guardar atención' }).click();
  await expect(page).toHaveURL(new RegExp(`/pacientes/${pet.id}$`));

  const visits = await (await request.get(`${API}/pets/${pet.id}/visits`, { headers: await staffHeaders(request) })).json();
  expect(visits[0]).toMatchObject({ reason: 'Control anual', diagnosis: 'Paciente sano. Condición corporal 5/9.' });
});

/** Abre el formulario de nueva atención y devuelve la condición de EXP03 con que empieza el usuario. */
async function openVisitForm(page, petId) {
  const assigned = page.waitForResponse((response) => response.url().includes('/experiments/EXP03/assignment'));
  await page.goto(`/pacientes/${petId}/atenciones/nueva`);
  const { condition } = await (await assigned).json();
  await expect(page.locator('#a-reason')).toBeVisible();
  return condition;
}

test('cambia el idioma a inglés', async ({ page }) => {
  await page.getByRole('button', { name: 'EN', exact: true }).click();

  await expect(page.getByRole('heading', { name: 'Patients' })).toBeVisible();
  await expect(page.getByRole('columnheader', { name: 'Age' })).toBeVisible();
});

test('la raíz y una dirección desconocida llevan a los pacientes', async ({ page }) => {
  // La landing enlaza a la raíz de la aplicación, no a /acceso.
  await page.goto('/');
  await expect(page.getByRole('heading', { name: 'Pacientes' })).toBeVisible();

  await page.goto('/no-existe');
  await expect(page.getByRole('heading', { name: 'Pacientes' })).toBeVisible();
});
