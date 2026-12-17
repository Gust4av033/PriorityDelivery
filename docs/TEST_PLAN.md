# Pruebas y criterios de aceptación

## Suite de dominio
`tests/PriorityDelivery.Tests/DomainTests.cs`: bases de modalidades, kilómetros incluidos,
recargos desglosados, límites de retorno, festivos, Emergencia sin duplicación nocturna,
impuesto/redondeo, límites de mercancía, fronteras horarias de El Salvador, transiciones terminales,
custodia, intervalos contiguos/solapados y neutralización de fórmulas en CSV. También cubre metadatos del
desglose (concepto, cantidad/unidad, tarifa y cálculo), compatibilidad de snapshots históricos sin esos campos,
rechazo de cargos incluidos y límites de km/pickup/espera.

## Integración real
`IntegrationTests.cs`: WebApplicationFactory y PostgreSQL/PostGIS real, migraciones EF, Identity, cookies y CSRF.
Variable `PRIORITY_TEST_DATABASE`, base exactamente `priority_delivery_test`, recreada por fixture.
No se utiliza EF InMemory ni SQLite como sustituto espacial.

Criterios:
- Anónimo recibe 401; Reader puede leer pero no modificar; sin CSRF se rechaza escritura.
- Repetir UUID/cuerpo devuelve misma respuesta; reutilizar con otro cuerpo devuelve 409.
- Versión antigua devuelve 409 y no pisa cambios.
- Coordenadas fuera del polígono se rechazan mediante PostGIS.
- Pedido recorre cotización, aceptación, estados hasta entrega; conserva tarifa, ETA original y ventanas.
- Emergencia sin disponibilidad explícita y reserva sobre descanso se rechazan.
- Dos confirmaciones simultáneas para capacidad uno: exactamente una se acepta.
- Ruta compartida respeta valor acumulado; no admite un servicio exclusivo incompatible.
- Incidencia después de recolección no permite cancelar/saltar custodia; devolución final no reabre.
- Crear una tarifa no la activa; publicar exige motivo/vigencia UTC, registra autor y referencias opcionales, y una
  publicación futura queda programada sin desplazar la vigente.
- Cotizaciones y contratos conservan reglas, desglose y montos históricos; las versiones/publicaciones son inmutables.
- Triggers impiden mutar tarifas, publicaciones y borrar auditoría.
- Entrada nula obligatoria devuelve 400, no error de servidor.
- Creación de usuarios idempotente sin contraseñas en respuestas ni verificadores rápidos en persistencia.
- Baja/reactivación y cambio de rol requieren concurrencia, auditan el actor, preservan un administrador activo y revocan sesiones antiguas; Reader no administra usuarios.
- Cambio de contraseña exige la anterior; TOTP se configura, se oculta en reintentos y se exige durante login si está activado.
- Catálogos paginados devuelven total/página sin romper el contrato array existente; búsqueda y página siguiente devuelven conjuntos disjuntos.
- Contactos/direcciones conservan historial, y horarios recurrentes nocturnos/cancelaciones mantienen UTC y motivo.
- Ampliar o reasignar reserva revalida capacidad, ruta/contrato, vehículo y custodia; nunca cambia el precio aceptado.
- Dashboard, movimientos, CSV y OpenAPI responden desde registros persistidos.
- Archivos privados: firma MIME, límites, descarga autenticada, pertenencia al pedido, SHA-256 y auditoría.
- Custodia: no se recolecta sin constancia; cinco intentos incorrectos quedan persistidos y bloquean el código.
- Vehículos: combustible genera un solo costo ante reintentos; odómetro no retrocede; mantenimiento bloquea
  asignación y una avería registra incidencia en los servicios comprometidos.

## Panel
`pnpm --dir apps/admin-web check`: TypeScript estricto, build Vite, Vitest para UTC/El Salvador, importes ausentes,
desglose de precio (concepto/cantidad/tarifa/cálculo) y advertencia de que una tasa 0 no es exención.
`pnpm --dir apps/admin-web test:e2e`: Chromium contra API y base reales; incluye alta/directorio de clientes,
pedido/custodia, TOTP/gestión de acceso, navegación claro/oscuro/móvil, GPS, horarios recurrentes, historial de
repartidor, vehículos y comprobación de costos en Finanzas.
Las capturas quedan en `apps/admin-web/test-results` y deben inspeccionarse visualmente.

## Expedientes y finanzas
- Suspensión conserva contrato; cerrar exige causa y responsable. Compensación prematura o duplicada rechazada.
- Evidencias no se pueden vincular a otro pedido ni modificar después del cierre; originales protegidos en PostgreSQL.
- Reintentos de compensación/reversión generan un solo asiento. Roles de consulta no pueden pagar compensaciones.
- Reversiones compensan el importe en reportes; mediciones sin fuente, antes del cierre o con versión obsoleta se rechazan.
- Navegador: abrir caso, vincular evidencia, resolver, compensar y comprobar Finanzas; revertir costo de vehículo.

## Documentos y aceptación
- Expedientes y documentos originales protegidos frente a modificación/borrado SQL; cambio de ETA no altera el snapshot.
- Carta de porte contiene el pedido correcto, aviso de borrador y texto escapado frente a HTML/script suministrado.
- Tokens ligados a un expediente, con rechazo de versión incorrecta, revocación y consumo; reintentos no duplican aceptación.
- Constancia interna exige evidencia del mismo pedido. El secreto del token no aparece en auditoría ni idempotencia.
- Navegador: crear versiones legales, emitir carta, descargar/verificar HTML y registrar aceptación documentada.

## GPS y rutas
- Señales continuas y precisas: detención/prolongada/movimiento; muestras imprecisas, tardías, con brechas o de otra etapa no crean falsas detenciones.
- Desvío sostenido, recuperación de ruta, aproximación única por etapa y pérdida/restablecimiento sin duplicados.
- Autenticación y pedido asignado; revocación, UUID/secuencias reutilizadas, fechas futuras y reintentos.
- Avisos persisten entre contextos/reinicios del procesador; acuse por usuario, sin ocultarlos a los demás.
- Ruta exige ubicación, geometría coherente, ventana compatible y aceptación expresa de margen negativo; contrato original inmutable.
- Navegador: revaloración manual de ruta, recepción de telemetría de prueba, aviso y acuse; alta/revocación de dispositivo.

## Recuperación
Respaldar en formato custom, restaurar en base nueva, comparar pedidos/clientes/cotizaciones/auditoría
y confirmar extensión PostGIS. Los scripts Compose deben comprobarse también en un equipo con Docker.

## Antes del lanzamiento (no cubierto todavía)
Pruebas de recuperación de contraseña y códigos TOTP de respaldo (todavía no implementados), carga/volumen,
conectividad intermitente, entrega de notificaciones externas, GPS de campo/desordenado/duplicado/impreciso,
archivos maliciosos, acceso por cliente/repartidor, protección de datos, HTTPS, auditoría de seguridad,
restauración programada y validación jurídica/física/de seguros. Accesibilidad automática completa pendiente;
el recorrido actual valida foco de diálogos, navegación móvil y contraste visual, no certificación WCAG.
