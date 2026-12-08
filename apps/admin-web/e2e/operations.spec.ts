import { test, expect } from '@playwright/test';
test.beforeEach(async ({ page }) => {
  test.skip(
    !process.env.PRIORITY_E2E_EMAIL || !process.env.PRIORITY_E2E_PASSWORD,
    'Requiere credenciales de desarrollo en entorno.',
  );
  await page.goto('/');
  await page.getByLabel('Correo electrónico', { exact: true }).fill(process.env.PRIORITY_E2E_EMAIL!);
  await page.getByLabel('Contraseña', { exact: true }).fill(process.env.PRIORITY_E2E_PASSWORD!);
  await page.getByRole('button', { name: 'Iniciar sesión', exact: true }).click();
  await expect(page.getByRole('heading', { name: 'Vista general', exact: true })).toBeVisible();
});
test('crea cliente y pedido con persistencia real, cotiza y cambia estado', async ({ page }) => {
  const suffix = Date.now();
  const errors: string[] = [];
  page.on('pageerror', (e) => errors.push(e.message));
  await page.getByRole('button', { name: 'Cobertura', exact: true }).click();
  await page.getByRole('button', { name: 'Nueva zona' }).click();
  const zoneDialog = page.getByRole('dialog');
  await zoneDialog.getByLabel('Nombre', { exact: true }).fill(`Zona E2E ${suffix}`);
  await zoneDialog
    .getByLabel('Polígono', { exact: false })
    .fill('[[-89.3,13.6],[-89.1,13.6],[-89.1,13.8],[-89.3,13.8],[-89.3,13.6]]');
  await zoneDialog.getByRole('button', { name: 'Guardar', exact: true }).click();
  await expect(zoneDialog).not.toBeVisible();
  await page.getByRole('button', { name: 'Clientes', exact: true }).click();
  await page.getByRole('button', { name: 'Nuevo cliente' }).click();
  const dialog = page.getByRole('dialog');
  await dialog.getByLabel('Nombre', { exact: true }).fill(`Prueba E2E ${suffix}`);
  await dialog.getByLabel('Teléfono', { exact: true }).fill('70000000');
  await dialog
    .getByLabel('Dirección habitual', { exact: true })
    .fill('Dirección ficticia exclusiva de desarrollo');
  await dialog.getByRole('button', { name: 'Guardar', exact: true }).click();
  await expect(dialog).not.toBeVisible();
  await expect(page.getByRole('cell', { name: `Prueba E2E ${suffix}`, exact: false })).toBeVisible();
  await page.reload();
  await expect(page.getByRole('heading', { name: 'Vista general' })).toBeVisible();
  await page.getByRole('button', { name: 'Pedidos', exact: true }).click();
  await page.getByRole('button', { name: 'Nueva solicitud' }).click();
  await dialog.getByLabel('Cliente remitente').selectOption({ label: `Prueba E2E ${suffix}` });
  await dialog.getByLabel('Nombre del destinatario').fill('Destinatario de prueba');
  await dialog.getByLabel('Teléfono del destinatario').fill('71111111');
  await dialog.getByLabel('Dirección de recolección').fill('Origen de prueba');
  await dialog.getByLabel('Dirección de entrega').fill('Destino de prueba');
  await dialog.getByLabel('Latitud recolección', { exact: true }).fill('13.70');
  await dialog.getByLabel('Longitud recolección', { exact: true }).fill('-89.20');
  await dialog.getByLabel('Latitud entrega', { exact: true }).fill('13.71');
  await dialog.getByLabel('Longitud entrega', { exact: true }).fill('-89.21');
  await dialog.getByLabel('Contenido', { exact: true }).fill('Documentos de prueba');
  await dialog.getByLabel('Peso (kg)', { exact: true }).fill('1');
  await dialog.getByLabel('Largo (cm)', { exact: true }).fill('20');
  await dialog.getByLabel('Ancho (cm)', { exact: true }).fill('15');
  await dialog.getByLabel('Alto (cm)', { exact: true }).fill('2');
  await dialog.getByLabel('Valor declarado USD', { exact: true }).fill('20');
  await dialog.getByLabel('Estado exterior', { exact: true }).fill('Íntegro');
  await dialog.getByRole('button', { name: 'Crear solicitud', exact: true }).click();
  await expect(page.getByRole('heading', { name: 'Información del servicio' })).toBeVisible();
  await page.getByLabel('Km de entrega', { exact: true }).fill('3');
  await page.getByLabel('Km hasta recolección', { exact: true }).fill('2');
  await page.getByLabel('Navegación hasta entrega (min)', { exact: true }).fill('30');
  await page.getByRole('button', { name: 'Calcular y guardar cotización' }).click();
  await expect(page.getByText('Cotizado', { exact: true }).first()).toBeVisible();
  await page.getByLabel('Siguiente estado').selectOption('PendingConfirmation');
  await page.getByLabel('Motivo o constancia').fill('Revisión de solicitud de prueba');
  await page.getByRole('button', { name: 'Registrar cambio de estado' }).click();
  await expect(page.getByRole('heading', { name: 'Confirmación y asignación manual' })).toBeVisible();
  expect(errors).toEqual([]);
});
test('modos claro y oscuro, navegación de módulos y pantalla móvil', async ({ page }) => {
  for (const label of [
    'Clientes',
    'Repartidores',
    'Disponibilidad',
    'Tarifas',
    'Cobertura',
    'Finanzas',
    'Auditoría',
    'Accesos',
  ]) {
    await page.getByRole('button', { name: label, exact: true }).click();
    await expect(page.getByRole('heading', { name: label, exact: true })).toBeVisible();
    await expect(page.getByRole('status')).toHaveCount(0);
    await expect(page.getByRole('alert')).toHaveCount(0);
  }
  await page.getByRole('button', { name: 'Resumen', exact: true }).click();
  await expect(page.getByRole('heading', { name: 'Demanda por horario', exact: true })).toBeVisible();
  await page.screenshot({ path: 'test-results/dashboard-light.png', fullPage: true });
  await page.getByRole('button', { name: 'Activar modo oscuro' }).click();
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'dark');
  await page.screenshot({ path: 'test-results/dashboard-dark.png', fullPage: true });
  await page.setViewportSize({ width: 390, height: 844 });
  await page.getByRole('button', { name: 'Mostrar navegación' }).click();
  await page.getByRole('button', { name: 'Pedidos', exact: true }).click();
  await expect(page.getByRole('heading', { name: 'Pedidos', exact: true })).toBeVisible();
  await expect(page.locator('aside')).toHaveAttribute('aria-hidden', 'true');
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
  await page.screenshot({ path: 'test-results/orders-mobile.png', fullPage: true });
});
