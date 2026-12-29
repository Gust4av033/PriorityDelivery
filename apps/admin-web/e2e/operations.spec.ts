import { test, expect } from '@playwright/test';
import { readFile } from 'node:fs/promises';
import { createHmac, randomBytes } from 'node:crypto';
import { localInput } from '../src/api';
function totp(secret: string) {
  const alphabet = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567';
  let buffer = 0;
  let bits = 0;
  const key: number[] = [];
  for (const character of secret) {
    buffer = (buffer << 5) | alphabet.indexOf(character);
    bits += 5;
    if (bits >= 8) {
      key.push((buffer >>> (bits - 8)) & 255);
      bits -= 8;
    }
  }
  const counter = Buffer.alloc(8);
  counter.writeBigUInt64BE(BigInt(Math.floor(Date.now() / 30000)));
  const digest = createHmac('sha1', Buffer.from(key)).update(counter).digest();
  const offset = digest[digest.length - 1]! & 15;
  const value =
    ((digest[offset]! & 127) << 24) |
    ((digest[offset + 1]! & 255) << 16) |
    ((digest[offset + 2]! & 255) << 8) |
    (digest[offset + 3]! & 255);
  return String(value % 1_000_000).padStart(6, '0');
}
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
  test.setTimeout(180000);
  const suffix = Date.now();
  const errors: string[] = [];
  page.on('pageerror', (e) => errors.push(e.message));
  await page.getByRole('button', { name: 'Documentos legales', exact: true }).click();
  for (const [kind, title] of [
    ['Terms', `Condiciones E2E ${suffix}`],
    ['Privacy', `Privacidad E2E ${suffix}`],
  ]) {
    await page.getByRole('button', { name: 'Nueva versión legal', exact: true }).click();
    await page.getByLabel('Tipo de documento').selectOption(kind);
    await page.getByLabel('Título del documento').fill(title);
    await page
      .getByLabel('Texto del borrador')
      .fill('BORRADOR DE PRUEBA E2E. Sin uso comercial. <script>prueba</script>');
    await page.getByRole('button', { name: 'Guardar versión legal', exact: true }).click();
    await expect(page.getByRole('dialog')).not.toBeVisible();
  }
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
  const phone = `7${String(suffix).slice(-7)}`;
  await dialog.getByLabel('Teléfono', { exact: true }).fill(phone);
  await dialog.getByRole('button', { name: 'Guardar', exact: true }).click();
  await expect(dialog).not.toBeVisible();
  await expect(page.getByRole('cell', { name: `Prueba E2E ${suffix}`, exact: false })).toBeVisible();
  await page.getByRole('button', { name: 'Nuevo cliente' }).click();
  await dialog.getByLabel('Nombre', { exact: true }).fill(`Otro cliente E2E ${suffix}`);
  await dialog.getByLabel('Teléfono', { exact: true }).fill(`${phone.slice(0, 4)}-${phone.slice(4)}`);
  await dialog.getByRole('button', { name: 'Guardar', exact: true }).click();
  await expect(dialog.getByRole('region', { name: 'Posibles clientes duplicados' })).toContainText(
    `Prueba E2E ${suffix}`,
  );
  await dialog.getByLabel('Revisé las coincidencias y necesito crear otra ficha').check();
  await dialog.getByRole('button', { name: 'Guardar', exact: true }).click();
  await expect(dialog).not.toBeVisible();
  const customerRow = page.getByRole('row').filter({ hasText: `Prueba E2E ${suffix}` });
  await customerRow.getByRole('button', { name: 'Detalle e historial', exact: true }).click();
  const customerDialog = page.getByRole('dialog').last();
  await customerDialog.getByRole('button', { name: 'Agregar contacto', exact: true }).click();
  let editor = page.getByRole('dialog').last();
  await editor.getByLabel('Rol del contacto').selectOption('Recipient');
  await editor.getByLabel('Nombre', { exact: true }).fill('Contacto E2E');
  await editor.getByLabel('Teléfono', { exact: true }).fill('71112222');
  await editor.getByLabel('Correo (opcional)').fill(`contacto-${suffix}@test.invalid`);
  await editor.getByRole('button', { name: 'Guardar contacto', exact: true }).click();
  await expect(page.getByRole('dialog')).toHaveCount(1);
  for (const [label, name, latitude, longitude] of [
    ['Casa E2E', 'Dirección de recolección E2E', '13.70', '-89.20'],
    ['Destino E2E', 'Dirección de entrega E2E', '13.71', '-89.21'],
  ]) {
    await customerDialog.getByRole('button', { name: 'Agregar dirección', exact: true }).click();
    editor = page.getByRole('dialog').last();
    await editor.getByLabel('Etiqueta', { exact: true }).fill(label);
    await editor.getByLabel('Dirección', { exact: true }).fill(name);
    await editor.getByLabel('Latitud', { exact: true }).fill(latitude);
    await editor.getByLabel('Longitud', { exact: true }).fill(longitude);
    await editor.getByLabel('Indicaciones de acceso').fill('Solo desarrollo');
    await editor.getByRole('button', { name: 'Guardar dirección', exact: true }).click();
    await expect(page.getByRole('dialog')).toHaveCount(1);
  }
  await expect(customerDialog.getByRole('cell', { name: 'Contacto E2E', exact: true })).toBeVisible();
  await expect(customerDialog.getByRole('cell', { name: 'Casa E2E', exact: true })).toBeVisible();
  await customerDialog
    .getByLabel('Recolección predeterminada')
    .selectOption({ label: 'Casa E2E · Dirección de recolección E2E' });
  await customerDialog
    .getByLabel('Entrega predeterminada')
    .selectOption({ label: 'Destino E2E · Dirección de entrega E2E' });
  const defaultsSaved = page.waitForResponse(
    (response) => response.url().endsWith('/default-addresses') && response.request().method() === 'PUT',
  );
  await customerDialog.getByRole('button', { name: 'Guardar direcciones predeterminadas' }).click();
  expect((await defaultsSaved).ok()).toBe(true);
  await customerDialog.getByRole('button', { name: 'Cerrar', exact: true }).click();
  await page.reload();
  await expect(page.getByRole('heading', { name: 'Vista general' })).toBeVisible();
  await page.getByRole('button', { name: 'Pedidos', exact: true }).click();
  await page.getByRole('button', { name: 'Nueva solicitud' }).click();
  await dialog.getByLabel('Cliente remitente').selectOption({ label: `Prueba E2E ${suffix}` });
  await expect(dialog.getByRole('textbox', { name: 'Nombre del destinatario', exact: true })).toHaveValue('Contacto E2E');
  await expect(dialog.getByRole('textbox', { name: 'Dirección de recolección', exact: true })).toHaveValue('Dirección de recolección E2E');
  await expect(dialog.getByRole('textbox', { name: 'Dirección de entrega', exact: true })).toHaveValue('Dirección de entrega E2E');
  await dialog.getByRole('textbox', { name: 'Nombre del destinatario', exact: true }).fill('Destinatario editado E2E');
  await dialog.getByLabel('Cliente remitente').selectOption({ label: `Otro cliente E2E ${suffix}` });
  await expect(dialog.getByRole('textbox', { name: 'Nombre del destinatario', exact: true })).toHaveValue('Destinatario editado E2E');
  await expect(dialog.getByRole('textbox', { name: 'Dirección de recolección', exact: true })).toHaveValue('');
  await dialog.getByLabel('Cliente remitente').selectOption({ label: `Prueba E2E ${suffix}` });
  await expect(dialog.getByRole('textbox', { name: 'Dirección de entrega', exact: true })).toHaveValue('Dirección de entrega E2E');
  await expect(dialog.getByRole('textbox', { name: 'Nombre del destinatario', exact: true })).toHaveValue('Destinatario editado E2E');
  await dialog.getByLabel('Contenido', { exact: true }).fill('Documentos de prueba');
  await dialog.getByLabel('Peso (kg)', { exact: true }).fill('1');
  await dialog.getByLabel('Largo (cm)', { exact: true }).fill('20');
  await dialog.getByLabel('Ancho (cm)', { exact: true }).fill('15');
  await dialog.getByLabel('Alto (cm)', { exact: true }).fill('2');
  await dialog.getByLabel('Valor declarado USD', { exact: true }).fill('20');
  await dialog.getByLabel('Estado exterior', { exact: true }).fill('Íntegro');
  const requestKeys: string[] = [];
  await page.route('**/api/orders', async (route) => {
    if (route.request().method() !== 'POST') return route.continue();
    requestKeys.push(route.request().headers()['idempotency-key']);
    if (requestKeys.length === 1) {
      await route.fulfill({ status: 503, json: { title: 'Interrupción de prueba' } });
    } else {
      await route.continue();
    }
  });
  await dialog.getByRole('button', { name: 'Crear solicitud', exact: true }).click();
  await expect(dialog.getByRole('alert')).toHaveText('Interrupción de prueba');
  await expect(dialog.getByLabel('Contenido', { exact: true })).toHaveValue('Documentos de prueba');
  await dialog.getByRole('button', { name: 'Crear solicitud', exact: true }).click();
  await expect(page.getByRole('heading', { name: 'Información del servicio' })).toBeVisible();
  await expect(
    page.getByRole('list', { name: 'Etapas del servicio' }).locator('[aria-current="step"]'),
  ).toContainText('Solicitud');
  expect(requestKeys).toHaveLength(2);
  expect(requestKeys[0]).toBeTruthy();
  expect(requestKeys[1]).toBe(requestKeys[0]);
  await page.unroute('**/api/orders');
  await page.getByLabel('Km de entrega', { exact: true }).fill('3');
  await page.getByLabel('Km hasta recolección', { exact: true }).fill('2');
  await page.getByLabel('Navegación hasta entrega (min)', { exact: true }).fill('30');
  await page.getByRole('button', { name: 'Calcular y guardar cotización' }).click();
  await expect(page.getByText('Cotizado', { exact: true }).first()).toBeVisible();
  await page.getByLabel('Siguiente estado').selectOption('PendingConfirmation');
  await page.getByLabel('Motivo o constancia').fill('Revisión de solicitud de prueba');
  await page.getByRole('button', { name: 'Registrar cambio de estado' }).click();
  await expect(page.getByRole('heading', { name: 'Confirmación y asignación manual' })).toBeVisible();
  const csrf = (await (await page.request.get('/api/auth/csrf')).json()).token;
  const headers = () => ({ 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': crypto.randomUUID() });
  const vehicleResponse = await page.request.post('/api/vehicles', {
    headers: headers(),
    data: {
      version: 0,
      plate: `E2E-${suffix}`,
      model: 'Motocicleta de prueba',
      status: 'Ready',
      capacityKg: 5,
      maxLengthCm: 38,
      maxWidthCm: 28,
      maxHeightCm: 26,
      odometerKm: 100,
      maintenanceDueKm: null,
      maintenanceDueAt: null,
      notes: 'Solo desarrollo',
    },
  });
  expect(vehicleResponse.ok()).toBe(true);
  const vehicle = await vehicleResponse.json();
  const courierResponse = await page.request.post('/api/couriers', {
    headers: headers(),
    data: {
      name: `Repartidor E2E ${suffix}`,
      phone: '70000001',
      status: 'Available',
      capacityKg: 5,
      maxConcurrentOrders: 1,
      restrictions: 'Solo desarrollo',
      version: 0,
    },
  });
  expect(courierResponse.ok()).toBe(true);
  const courier = await courierResponse.json();
  const assignment = await page.request.post(`/api/couriers/${courier.id}/vehicle`, {
    headers: headers(),
    data: { version: courier.version, vehicleId: vehicle.id },
  });
  expect(assignment.ok()).toBe(true);
  const slotResponse = await page.request.post('/api/availability', {
    headers: headers(),
    data: {
      courierId: courier.id,
      start: new Date(Date.now() - 60000).toISOString(),
      end: new Date(Date.now() + 8 * 3600000).toISOString(),
      blocked: false,
      note: 'Turno E2E',
    },
  });
  expect(slotResponse.ok()).toBe(true);
  await page.getByRole('combobox', { name: 'Repartidor', exact: true }).selectOption(courier.id);
  await page
    .getByLabel('Reservar capacidad hasta · El Salvador')
    .fill(localInput(new Date(Date.now() + 7 * 3600000).toISOString()));
  await page.getByLabel('Persona que acepta precio y condiciones').fill('Aceptante E2E');
  await page
    .getByLabel('Ubicación, carga, seguridad, rentabilidad y compromisos revisados; ruta compatible')
    .check();
  await page.getByRole('button', { name: 'Confirmar y reservar capacidad' }).click();
  await expect(page.getByText('Confirmado', { exact: true }).first()).toBeVisible();
  for (const state of ['ToPickup', 'AtPickup']) {
    await page.getByLabel('Siguiente estado').selectOption(state);
    await page.getByLabel('Motivo o constancia').fill('Recorrido E2E');
    await page.getByRole('button', { name: 'Registrar cambio de estado' }).click();
    await expect(
      page
        .getByText(state === 'ToPickup' ? 'En camino a recolección' : 'En punto de recolección', {
          exact: true,
        })
        .first(),
    ).toBeVisible();
  }
  await page.getByText('Adjuntar evidencia privada', { exact: true }).click();
  await page.getByLabel('Archivo de evidencia').setInputFiles({
    name: 'constancia-e2e.pdf',
    mimeType: 'application/pdf',
    buffer: Buffer.from('%PDF-1.7\nE2E fixture\n%%EOF'),
  });
  await page.getByLabel('Descripción de la evidencia').fill('Archivo exclusivo de prueba');
  await page.getByRole('button', { name: 'Guardar evidencia' }).click();
  await expect(page.getByRole('link', { name: 'constancia-e2e.pdf ↓' })).toBeVisible();
  await page.getByText('Emitir código de una etapa', { exact: true }).click();
  const code = await page.getByLabel('Código que se verificará').inputValue();
  await page.getByRole('button', { name: 'Activar código', exact: true }).click();
  const verification = page
    .locator('details')
    .filter({ has: page.getByText('Verificar código y guardar constancia', { exact: true }) });
  await verification.locator('summary').click();
  const challenge = page.getByLabel('Código activo para verificar');
  await expect(challenge.locator('option')).toHaveCount(2, { timeout: 15000 });
  await challenge.selectOption({ index: 1 });
  await page.getByLabel('Código recibido de la persona').fill(code);
  await page.getByLabel('Nombre de quien entrega o recibe').fill('Persona custodia E2E');
  await page.getByLabel('Estado exterior comprobado').fill('Íntegro');
  await page.getByRole('button', { name: 'Verificar y registrar constancia' }).click();
  await expect(page.getByRole('cell', { name: 'Persona custodia E2E' })).toBeVisible();
  await page.getByLabel('Siguiente estado').selectOption('Collected');
  await page.getByLabel('Motivo o constancia').fill('Custodia comprobada E2E');
  await page.getByRole('button', { name: 'Registrar cambio de estado' }).click();
  await expect(page.getByText('Recolectado', { exact: true }).first()).toBeVisible();
  await page.getByText('Planificar o revalorar ruta', { exact: true }).click();
  await page.getByLabel('Geometría verificada [longitud,latitud]').fill('[[-89.20,13.70],[-89.21,13.71]]');
  await page.getByLabel('Navegación restante de la etapa (min)').fill('30');
  await page.getByLabel('Distancia restante de la etapa (km)').fill('3');
  await page.getByLabel('Costo total estimado del pedido USD').fill('1');
  await page.getByLabel('Fuente y hora de verificación de navegación').fill('Ruta ficticia exclusiva E2E');
  await page.getByLabel('Revisión de seguridad y restricciones').fill('Revisión exclusiva de prueba');
  await page.getByLabel('Motivo de planificación o cambio de ruta').fill('Ruta de prueba E2E');
  await page.getByLabel('Verifiqué manualmente la ubicación inicial si no hay GPS reciente').check();
  await page.getByRole('button', { name: 'Validar y guardar ruta' }).click();
  await expect(page.getByText('Versiones de ruta', { exact: true })).toBeVisible();
  const trackingToken = randomBytes(32).toString('hex');
  const deviceResponse = await page.request.post('/api/tracking/devices', {
    headers: headers(),
    data: { courierId: courier.id, name: `GPS E2E ${suffix}`, token: trackingToken },
  });
  expect(deviceResponse.ok()).toBe(true);
  const device = await deviceResponse.json();
  const ordersResponse = await page.request.get('/api/orders');
  const trackingOrder = (await ordersResponse.json()).items.find(
    (o: { courierId: string }) => o.courierId === courier.id,
  );
  const gpsResponse = await page.request.post(`/integrations/telemetry/${device.id}`, {
    headers: { Authorization: `Bearer ${trackingToken}`, 'Idempotency-Key': crypto.randomUUID() },
    data: {
      eventId: crypto.randomUUID(),
      deviceId: device.id,
      courierId: courier.id,
      orderId: trackingOrder.id,
      sequence: 1,
      capturedAt: new Date().toISOString(),
      latitude: 13.71,
      longitude: -89.21,
      accuracyMeters: 8,
      speedMetersPerSecond: 3,
      headingDegrees: null,
    },
  });
  expect(gpsResponse.ok()).toBe(true);
  await expect(page.getByText('Aproximación al punto de entrega.', { exact: true })).toBeVisible();
  await page.getByRole('button', { name: 'Abrir expediente', exact: true }).click();
  await page.getByLabel('Descripción del caso').fill(`Daño de prueba ${suffix}`);
  await page.getByRole('button', { name: 'Registrar expediente', exact: true }).click();
  const caseDialog = page.getByRole('dialog');
  await expect(caseDialog.getByRole('heading', { name: 'Expediente de incidencia' })).toBeVisible();
  await caseDialog.getByLabel('Evidencia del pedido').selectOption({ index: 1 });
  await caseDialog.getByRole('button', { name: 'Vincular evidencia' }).click();
  await expect(caseDialog.getByRole('link', { name: 'constancia-e2e.pdf', exact: true })).toBeVisible();
  await caseDialog.getByLabel('Nuevo estado del expediente').selectOption('Resolved');
  await caseDialog.getByLabel('Causa o resultado de investigación').fill('Causa de prueba');
  await caseDialog.getByLabel('Responsable de resolución').fill('Responsable E2E');
  await caseDialog.getByLabel('Resolución', { exact: true }).fill('Compensación de prueba');
  await caseDialog.getByLabel('Nota de seguimiento').fill('Cierre E2E');
  await caseDialog.getByRole('button', { name: 'Guardar seguimiento' }).click();
  await caseDialog.getByText('Registrar compensación', { exact: true }).click();
  await caseDialog.getByLabel('Compensación USD').fill('1.50');
  await caseDialog.getByLabel('Motivo y comprobante').fill(`Pago E2E ${suffix}`);
  await caseDialog.getByRole('button', { name: 'Registrar compensación pagada' }).click();
  await expect(caseDialog.getByText('Compensación registrada en Finanzas:', { exact: false })).toBeVisible();
  await caseDialog.getByRole('button', { name: 'Cerrar', exact: true }).click();
  await page.getByText('Emitir expediente y carta de porte', { exact: true }).click();
  await page.getByLabel('Versión de condiciones generales').selectOption(
    (await page
      .getByLabel('Versión de condiciones generales')
      .locator('option')
      .filter({ hasText: `Condiciones E2E ${suffix}` })
      .getAttribute('value')) as string,
  );
  await page.getByLabel('Versión de privacidad').selectOption(
    (await page
      .getByLabel('Versión de privacidad')
      .locator('option')
      .filter({ hasText: `Privacidad E2E ${suffix}` })
      .getAttribute('value')) as string,
  );
  await page.getByLabel('Motivo de emisión del expediente').fill('Carta de porte de prueba');
  await page.getByRole('button', { name: 'Emitir expediente de borrador', exact: true }).click();
  const downloaded = page.waitForEvent('download');
  await page.getByRole('link', { name: 'Descargar carta de porte', exact: true }).click();
  const download = await downloaded;
  const html = await readFile((await download.path())!, 'utf8');
  expect(html).toContain('BORRADOR');
  expect(html).toContain('&lt;script&gt;');
  expect(html).not.toContain('<script>');
  await page.getByRole('button', { name: 'Ver expediente legal', exact: true }).click();
  await page.getByLabel('Persona que acepta el documento').fill('Aceptante E2E');
  await page.getByLabel('Evidencia de aceptación').selectOption({ index: 1 });
  await page.getByLabel('Referencia y alcance de la constancia').fill('Constancia documental solo de prueba');
  await page.getByRole('button', { name: 'Registrar constancia documentada' }).click();
  await expect(page.getByRole('heading', { name: 'Constancia de aceptación', exact: true })).toBeVisible();
  await page.getByRole('dialog').getByRole('button', { name: 'Cerrar', exact: true }).click();
  await page.getByRole('button', { name: 'Finanzas', exact: true }).click();
  await expect(page.getByRole('cell').filter({ hasText: `Pago E2E ${suffix}` })).toBeVisible();
  await page.getByRole('button', { name: 'Avisos', exact: true }).click();
  const noticeRow = page.getByRole('row').filter({ hasText: trackingOrder.reference });
  await expect(noticeRow).toBeVisible();
  await noticeRow.getByRole('button', { name: 'Marcar como leído', exact: true }).click();
  await expect(noticeRow).not.toBeVisible();
  expect(errors).toEqual([]);
});
test('modos claro y oscuro, resumen por período, tarifario y pantalla móvil', async ({ page }) => {
  test.setTimeout(90000);
  for (const label of [
    'Clientes',
    'Repartidores',
    'Vehículos',
    'Incidencias',
    'Dispositivos GPS',
    'Avisos',
    'Disponibilidad',
    'Tarifas',
    'Cobertura',
    'Finanzas',
    'Documentos legales',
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
  await page.getByRole('button', { name: 'Hoy', exact: true }).click();
  await expect(page.getByLabel('Dashboard desde')).not.toHaveValue('');
  await expect(page.getByLabel('Dashboard hasta')).not.toHaveValue('');
  await page.getByRole('button', { name: 'Últimos 30 días', exact: true }).click();
  await expect(page.getByLabel('Dashboard desde')).toHaveValue('');
  await expect(page.getByLabel('Dashboard hasta')).toHaveValue('');
  await page.getByRole('button', { name: 'Últimos 7 días', exact: true }).click();
  await expect(page.getByLabel('Dashboard desde')).not.toHaveValue('');
  await page.getByRole('button', { name: 'Últimos 30 días', exact: true }).click();
  await expect(page.getByRole('heading', { name: 'Pulso de la operación', exact: true })).toBeVisible();
  await expect(
    page.getByRole('link', { name: 'Exportar pedidos', exact: true }),
  ).toHaveAttribute('href', '/api/reports/orders.csv');
  await page.screenshot({ path: 'test-results/dashboard-light.png', fullPage: true });

  await page.getByRole('button', { name: 'Tarifas', exact: true }).click();
  await expect(page.locator('.tariff-mode')).toHaveCount(4);
  for (const label of ['Estándar', 'Express', 'Urgente', 'Emergencia']) {
    await expect(page.locator('.tariff-modes')).toContainText(label);
  }
  const pricesTab = page.getByRole('button', { name: 'Precios y recargos', exact: true });
  const guideTab = page.getByRole('button', { name: 'Cómo se calcula', exact: true });
  const limitsTab = page.getByRole('button', { name: 'Límites de carga', exact: true });
  const opsTab = page.getByRole('button', { name: 'Operación y GPS', exact: true });
  await expect(pricesTab).toHaveAttribute('aria-pressed', 'true');
  await expect(page.locator('.tariff-surcharges')).toContainText(
    'Tasa de impuesto configurada sobre el subtotal',
  );
  await page.screenshot({ path: 'test-results/tariffs-prices.png', fullPage: true });
  await limitsTab.click();
  await expect(page.getByRole('heading', { name: 'Peso y dimensiones por envío', exact: true })).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Topes de valor declarado', exact: true })).toBeVisible();
  await expect(page.locator('.tariff-view')).toHaveCount(0);
  await opsTab.click();
  await expect(page.getByRole('heading', { name: 'Ventanas y márgenes de ETA', exact: true })).toBeVisible();
  await expect(page.locator('.tariff-pair')).toContainText('Intervalo máximo entre muestras GPS continuas');
  await page.getByRole('button', { name: /^Historial \(/ }).click();
  await expect(page.getByRole('heading', { name: 'Historial de versiones', exact: true })).toBeVisible();
  await expect(page.getByRole('columnheader', { name: 'Base Estándar / Urgente', exact: true })).toBeVisible();
  await expect(page.getByRole('row').nth(1)).toBeVisible();
  await guideTab.click();
  await expect(page.getByRole('heading', { name: 'Cómo se calcula cada cotización', exact: true })).toBeVisible();
  await expect(page.getByText('Paso 1 · Base por modalidad', { exact: true })).toBeVisible();
  await page.getByRole('button', { name: 'Ver todo', exact: true }).click();
  await expect(page.getByRole('heading', { name: 'Cómo se calcula cada cotización', exact: true })).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Historial de versiones', exact: true })).toBeVisible();
  await expect(page.locator('.tariff-mode')).toHaveCount(4);
  await page.screenshot({ path: 'test-results/tariffs-all.png', fullPage: true });
  await page.getByRole('button', { name: '+ Nueva versión', exact: true }).click();
  const tariffDialog = page.getByRole('dialog');
  await expect(tariffDialog.getByLabel('Nombre de la versión', { exact: true })).toBeVisible();
  await expect(tariffDialog.locator('input[type="number"]')).toHaveCount(39);
  await expect(tariffDialog.getByLabel('Tarifa base (USD)', { exact: true })).toHaveCount(4);
  await expect(tariffDialog.getByLabel('Km adicional (USD/km)', { exact: true })).toHaveCount(4);
  await expect(
    tariffDialog.getByLabel('Retorno interdepartamental imputable (USD/km)', { exact: true }),
  ).toBeVisible();
  await expect(
    tariffDialog.getByLabel('Tasa de impuesto configurada sobre el subtotal (decimal 0–1)', { exact: true }),
  ).toBeVisible();
  await expect(
    tariffDialog.getByLabel('Intervalo máximo entre muestras GPS continuas (s (5–120))', { exact: true }),
  ).toBeVisible();
  await tariffDialog.getByRole('button', { name: 'Cerrar', exact: true }).click();
  await expect(tariffDialog).not.toBeVisible();

  await page.getByRole('button', { name: 'Resumen', exact: true }).click();
  await expect(page.getByRole('heading', { name: 'Demanda por horario', exact: true })).toBeVisible();
  await page.getByRole('button', { name: 'Activar modo oscuro' }).click();
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'dark');
  await page.screenshot({ path: 'test-results/dashboard-dark.png', fullPage: true });
  await page.setViewportSize({ width: 390, height: 844 });
  await page.getByRole('button', { name: 'Mostrar navegación' }).click();
  await page.getByRole('button', { name: 'Pedidos', exact: true }).click();
  await expect(page.getByRole('heading', { name: 'Pedidos', exact: true })).toBeVisible();
  await expect(page.locator('aside')).toHaveAttribute('aria-hidden', 'true');
  const pendingChip = page.getByRole('button', { name: 'Pendiente de confirmación', exact: true });
  await pendingChip.click();
  await expect(pendingChip).toHaveAttribute('aria-pressed', 'true');
  await expect(page.getByLabel('Filtrar por estado')).toHaveValue('PendingConfirmation');
  await page.getByRole('button', { name: 'Todos', exact: true }).click();
  await expect(page.getByLabel('Filtrar por estado')).toHaveValue('');
  await expect(page.locator('.order-metrics')).toContainText('Urgentes / Emergencia en vista');
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
  await page.screenshot({ path: 'test-results/orders-mobile.png', fullPage: true });
  await page.getByRole('button', { name: 'Mostrar navegación' }).click();
  await page.getByRole('button', { name: 'Tarifas', exact: true }).click();
  await expect(page.getByRole('heading', { name: 'Tarifas', exact: true })).toBeVisible();
  await expect(page.locator('.tariff-mode')).toHaveCount(4);
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
  await page.screenshot({ path: 'test-results/tariffs-mobile.png', fullPage: true });
});

test('administra roles y baja de accesos desde el panel', async ({ page }) => {
  test.setTimeout(60000);
  const suffix = Date.now();
  const email = `acceso-${suffix}@test.invalid`;
  const password = 'Development-Only!9a';
  const replacement = 'Changed-Only!8b';
  await page.getByRole('button', { name: 'Accesos', exact: true }).click();
  const search = page.getByLabel('Buscar acceso por correo');
  const selfEmail = await page.locator('.account strong').innerText();
  await search.fill(selfEmail);
  await expect(
    page.getByRole('row').filter({ hasText: selfEmail }).getByRole('button', { name: 'Administrar acceso' }),
  ).toBeDisabled();

  await search.fill(email);
  await page.getByLabel('Correo', { exact: true }).fill(email);
  await page.getByLabel('Contraseña inicial').fill(password);
  const role = page.getByRole('combobox', { name: 'Rol', exact: true });
  await role.scrollIntoViewIfNeeded();
  await role.selectOption('Dispatcher');
  const create = page.getByRole('button', { name: 'Crear usuario', exact: true });
  await create.scrollIntoViewIfNeeded();
  await create.click();
  const row = page.getByRole('row').filter({ hasText: email });
  await expect(row).toContainText('Operador');
  await expect(row).toContainText('Activo');

  await row.getByRole('button', { name: 'Administrar acceso' }).click();
  let dialog = page.getByRole('dialog');
  await dialog.getByRole('combobox', { name: 'Rol', exact: true }).selectOption('Reader');
  await dialog.getByLabel('Acceso activo').uncheck();
  await dialog.getByRole('button', { name: 'Guardar acceso', exact: true }).click();
  await expect(dialog).not.toBeVisible();
  await expect(row).toContainText('Consulta');
  await expect(row).toContainText('Desactivado');

  await row.getByRole('button', { name: 'Administrar acceso' }).click();
  dialog = page.getByRole('dialog');
  await dialog.getByLabel('Acceso activo').check();
  await dialog.getByRole('button', { name: 'Guardar acceso', exact: true }).click();
  await expect(dialog).not.toBeVisible();
  await expect(row).toContainText('Activo');

  await page.getByRole('button', { name: 'Cerrar sesión', exact: true }).click();
  await page.getByLabel('Correo electrónico', { exact: true }).fill(email);
  await page.getByLabel('Contraseña', { exact: true }).fill(password);
  await page.getByRole('button', { name: 'Iniciar sesión', exact: true }).click();
  await expect(page.getByRole('heading', { name: 'Vista general', exact: true })).toBeVisible();
  await page.getByRole('button', { name: 'Seguridad de la cuenta', exact: true }).click();
  const security = page.getByRole('dialog');
  await security.getByLabel('Contraseña actual').fill(password);
  await security.getByLabel('Contraseña nueva').fill(replacement);
  await security.getByRole('button', { name: 'Actualizar contraseña y salir', exact: true }).click();
  await expect(page.getByLabel('Correo electrónico', { exact: true })).toBeVisible();
  await page.getByLabel('Correo electrónico', { exact: true }).fill(email);
  await page.getByLabel('Contraseña', { exact: true }).fill(replacement);
  await page.getByRole('button', { name: 'Iniciar sesión', exact: true }).click();
  await expect(page.getByRole('heading', { name: 'Vista general', exact: true })).toBeVisible();

  await page.getByRole('button', { name: 'Seguridad de la cuenta', exact: true }).click();
  const authenticator = page.getByRole('dialog');
  await authenticator.getByRole('button', { name: 'Generar clave de autenticador', exact: true }).click();
  const secret = await authenticator.getByLabel('Clave manual del autenticador').inputValue();
  await authenticator.getByLabel('Código de verificación de seis dígitos').fill(totp(secret));
  await authenticator
    .getByRole('button', { name: 'Activar autenticador y cerrar sesión', exact: true })
    .click();
  await expect(page.getByLabel('Correo electrónico', { exact: true })).toBeVisible();
  await page.getByLabel('Correo electrónico', { exact: true }).fill(email);
  await page.getByLabel('Contraseña', { exact: true }).fill(replacement);
  await page.getByRole('button', { name: 'Iniciar sesión', exact: true }).click();
  const code = page.getByLabel('Código del autenticador para iniciar sesión');
  await expect(code).toBeVisible();
  await code.fill(totp(secret));
  await page.getByRole('button', { name: 'Verificar autenticador', exact: true }).click();
  await expect(page.getByRole('heading', { name: 'Vista general', exact: true })).toBeVisible();
});

test('registra y revoca un dispositivo GPS desde administración', async ({ page }) => {
  const suffix = Date.now();
  const csrf = await (await page.request.get('/api/auth/csrf')).json();
  const response = await page.request.post('/api/couriers', {
    headers: { 'X-CSRF-TOKEN': csrf.token, 'Idempotency-Key': crypto.randomUUID() },
    data: {
      name: `Repartidor GPS UI ${suffix}`,
      phone: '70000000',
      status: 'OffDuty',
      capacityKg: 5,
      maxConcurrentOrders: 1,
      restrictions: 'Solo pruebas',
      version: 0,
    },
  });
  expect(response.ok()).toBe(true);
  const courier = await response.json();
  await page.getByRole('button', { name: 'Repartidores', exact: true }).click();
  await page.getByLabel('Buscar por nombre o teléfono').fill(`Repartidor GPS UI ${suffix}`);
  const courierRow = page.getByRole('row').filter({ hasText: `Repartidor GPS UI ${suffix}` });
  await courierRow.getByRole('button', { name: 'Servicios e historial', exact: true }).click();
  const history = page.getByRole('dialog');
  await expect(history).toContainText('No hay servicios asociados a este repartidor.');
  await history.getByRole('button', { name: 'Cerrar', exact: true }).click();
  await page.getByRole('button', { name: 'Dispositivos GPS', exact: true }).click();
  await page.getByRole('button', { name: 'Registrar dispositivo', exact: true }).click();
  await page.getByLabel('Repartidor del dispositivo').selectOption(courier.id);
  await page.getByLabel('Nombre del dispositivo').fill(`Dispositivo UI ${suffix}`);
  await page.getByRole('button', { name: 'Crear credencial GPS', exact: true }).click();
  await expect(page.getByText('Credencial generada.', { exact: false })).toBeVisible();
  await page.getByRole('dialog').getByRole('button', { name: 'Cerrar', exact: true }).click();
  await page
    .getByRole('row')
    .filter({ hasText: `Dispositivo UI ${suffix}` })
    .getByRole('button', { name: 'Revocar dispositivo', exact: true })
    .click();
  await page.getByLabel('Motivo de revocación').fill('Fin de prueba UI');
  await page.getByRole('button', { name: 'Confirmar revocación del dispositivo', exact: true }).click();
  await expect(
    page
      .getByRole('row')
      .filter({ hasText: `Dispositivo UI ${suffix}` })
      .getByRole('cell', { name: 'Revocado', exact: true }),
  ).toBeVisible();
});

test('crea horario nocturno recurrente y lo cancela conservando historial', async ({ page }) => {
  const suffix = Date.now();
  const csrf = await (await page.request.get('/api/auth/csrf')).json();
  const courierResponse = await page.request.post('/api/couriers', {
    headers: { 'X-CSRF-TOKEN': csrf.token, 'Idempotency-Key': crypto.randomUUID() },
    data: {
      name: `Repartidor horario ${suffix}`,
      phone: '70000000',
      status: 'OffDuty',
      capacityKg: 5,
      maxConcurrentOrders: 1,
      restrictions: 'Horario recurrente de prueba',
      version: 0,
    },
  });
  expect(courierResponse.ok()).toBe(true);
  const courier = await courierResponse.json();
  await page.getByRole('button', { name: 'Disponibilidad', exact: true }).click();
  await page.getByRole('button', { name: 'Crear horario recurrente', exact: true }).click();
  const dialog = page.getByRole('dialog');
  const firstNight = new Date();
  firstNight.setDate(firstNight.getDate() + 3);
  const date = new Date(firstNight.getTime() - firstNight.getTimezoneOffset() * 60000)
    .toISOString()
    .slice(0, 10);
  const weekday = ['Domingo', 'Lunes', 'Martes', 'Miércoles', 'Jueves', 'Viernes', 'Sábado'][
    firstNight.getDay()
  ];
  await dialog.getByRole('combobox', { name: 'Repartidor', exact: true }).selectOption(courier.id);
  await dialog.getByLabel('Desde · fecha local').fill(date);
  await dialog.getByLabel('Hasta · máximo 90 días').fill(date);
  await dialog.getByLabel('Inicio · hora El Salvador').fill('22:00');
  await dialog.getByLabel('Fin · El Salvador (menor significa día siguiente)').fill('02:00');
  await dialog.getByLabel(weekday, { exact: true }).check();
  await dialog.getByLabel('Descripción').fill(`Turno nocturno E2E ${suffix}`);
  await dialog.getByRole('button', { name: 'Guardar serie', exact: true }).click();
  await expect(dialog).not.toBeVisible();
  const row = page.getByRole('row').filter({ hasText: `Turno nocturno E2E ${suffix}` });
  await expect(row).toBeVisible();
  await row.getByRole('button', { name: 'Editar / cancelar', exact: true }).click();
  const editor = page.getByRole('dialog');
  await editor.getByLabel('Intervalo vigente', { exact: true }).uncheck();
  await editor.getByLabel('Motivo del cambio o cancelación').fill('Cancelación auditable E2E');
  await editor.getByRole('button', { name: 'Guardar cambio de disponibilidad', exact: true }).click();
  await expect(
    page
      .getByRole('row')
      .filter({ hasText: `Repartidor horario ${suffix}` })
      .filter({ hasText: 'Cancelado · Cancelación auditable E2E' }),
  ).toBeVisible();
});

test('registra vehículo y combustible desde el panel y verifica el costo en finanzas', async ({ page }) => {
  const plate = `UI-${Date.now()}`;
  await page.getByRole('button', { name: 'Vehículos', exact: true }).click();
  await page.getByRole('button', { name: 'Nuevo vehículo' }).click();
  const dialog = page.getByRole('dialog');
  await dialog.getByLabel('Matrícula', { exact: true }).fill(plate);
  await dialog.getByLabel('Marca y modelo').fill('Motocicleta de pruebas UI');
  await dialog.getByRole('button', { name: 'Guardar', exact: true }).click();
  await expect(dialog).not.toBeVisible();
  await page
    .getByRole('row')
    .filter({ hasText: plate })
    .getByRole('button', { name: 'Historial y gastos' })
    .click();
  await page.getByText('Registrar combustible, mantenimiento o gasto', { exact: true }).click();
  await page.getByLabel('Lectura de odómetro (opcional)').fill('10');
  await page.getByLabel('Litros (solo combustible)').fill('1');
  await page.getByLabel('Costo USD', { exact: true }).fill('1.25');
  await page.getByLabel('Concepto del gasto o lectura').fill(`Combustible ${plate}`);
  await page.getByRole('button', { name: 'Registrar movimiento del vehículo' }).click();
  await expect(page.getByRole('cell', { name: `Combustible ${plate}`, exact: false })).toBeVisible();
  await page.getByRole('button', { name: 'Finanzas', exact: true }).click();
  await expect(
    page.getByRole('cell', { name: `${plate} · Fuel: Combustible ${plate}`, exact: true }),
  ).toBeVisible();
  await page
    .getByRole('row')
    .filter({ hasText: `${plate} · Fuel: Combustible ${plate}` })
    .getByRole('button', { name: 'Revertir', exact: true })
    .click();
  await page.getByLabel('Motivo de reversión').fill(`Reversión E2E ${plate}`);
  await page.getByRole('button', { name: 'Confirmar reversión' }).click();
  await expect(page.getByRole('cell').filter({ hasText: `Reversión E2E ${plate}` })).toBeVisible();
  await expect(
    page
      .getByRole('row')
      .filter({ hasText: `${plate} · Fuel: Combustible ${plate}` })
      .getByRole('cell', { name: 'Revertido', exact: true }),
  ).toBeVisible();
});
