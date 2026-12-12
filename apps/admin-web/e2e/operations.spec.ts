import { test, expect } from '@playwright/test';
import { readFile } from 'node:fs/promises';
import { randomBytes } from 'node:crypto';
import { localInput } from '../src/api';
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
  test.setTimeout(90000);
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
  await page.getByText('Verificar código y guardar constancia', { exact: true }).click();
  await page.getByLabel('Código activo para verificar').selectOption({ index: 1 });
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
test('modos claro y oscuro, navegación de módulos y pantalla móvil', async ({ page }) => {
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
