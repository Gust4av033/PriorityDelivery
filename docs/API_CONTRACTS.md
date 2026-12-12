# Contratos de integración

Base `/api`. JSON camelCase, enums como strings, UUID, fechas ISO 8601 UTC terminadas en `Z`, USD.
No calcular precios definitivos en consumidores JavaScript: el backend usa decimal y guarda el resultado.
OpenAPI autenticado: `GET /openapi/v1.json` (Admin). `packages/contracts` reserva esquemas futuros.

## Seguridad y escrituras internas
1. `GET /api/auth/csrf` devuelve `{token}` y cookie antiforgery.
2. `POST /api/auth/login {email,password}` con `X-CSRF-TOKEN` y cookies del mismo origen.
3. Volver a obtener CSRF tras login (cambió la identidad). `GET /auth/me` devuelve email/roles.
4. Toda escritura de negocio: `Idempotency-Key: <UUID nuevo>` y `X-CSRF-TOKEN`.
   Reintentar la **misma solicitud** con la misma clave ante error de red; cuerpo diferente requiere clave nueva.
5. Mutaciones de entidades existentes incluyen `version` recibida. 409 exige recargar y revisar.
6. `POST /auth/logout` invalida cookie. Nunca guardar contraseña/token de sesión en localStorage.

Errores: ProblemDetails con `title`, `status`, ocasional `traceId`; 400 regla/validación/CSRF, 401 sesión,
403 rol, 404 recurso, 409 versión/idempotencia, 429 frecuencia, 500 error interno sin datos sensibles.
401/403 también pueden tener cuerpo vacío, según middleware de autenticación.

## Recursos implementados
| Ruta | Operaciones | Permiso de escritura |
|---|---|---|
| `/customers` | GET búsqueda `q`, POST; PUT `/{id}` | Admin, Dispatcher |
| `/couriers` | GET, POST; PUT `/{id}` | Admin, Dispatcher |
| `/availability` | GET (`courierId`), POST horario/bloqueo | Admin, Dispatcher |
| `/coverage` | GET, POST; PUT `/{id}` | Admin |
| `/tariffs` | GET versiones descendentes, POST versión inmutable | Admin |
| `/orders` | GET (`q`, `status`, `customerId`, `page`), POST; GET/PUT `/{id}` | Admin, Dispatcher |
| `/orders/{id}/quotes` | POST `{version,tariffVersionId,inputs}` | Admin, Dispatcher |
| `/orders/{id}/transition` | POST `{version,status,note,lostRequest}` | Admin, Dispatcher |
| `/orders/{id}/confirm` | POST asignación/aceptación manual | Admin, Dispatcher |
| `/orders/{id}/eta` | POST `{version,eta,reason}` | Admin, Dispatcher |
| `/ledger` | GET (`from`,`to`), POST movimiento | Admin |
| `/dashboard` | GET (`from`,`to`) | Solo lectura |
| `/reports/orders.csv` | GET (`from`,`to`) | Solo lectura |
| `/audit` | GET (`entityId`) últimos 200 | Admin también para lectura |
| `/users` | POST usuario/rol | Admin |
| `/vehicles` | GET, POST; GET/PUT `/{id}` | Admin, Dispatcher |
| `/vehicles/{id}/logs` | POST lectura, combustible, mantenimiento o gasto; costo vinculado transaccionalmente | Admin, Dispatcher |
| `/couriers/{id}/vehicle` | POST `{version,vehicleId}` | Admin, Dispatcher |
| `/orders/{id}/custody` | GET evidencias, constancias y desafíos sin códigos | Solo lectura |
| `/orders/{id}/evidence` | POST `{fileName,contentType,content,description}`, contenido base64, máximo 2 MiB | Admin, Dispatcher |
| `/orders/{id}/evidence/{evidenceId}/download` | GET adjunto privado y auditoría de descarga | Solo lectura |
| `/orders/{id}/custody/challenges` | POST `{stage,code,expiresAt}` | Admin, Dispatcher |
| `/orders/{id}/custody/receipts` | POST `{version,challengeId,code,personName,exteriorCondition,notes,evidenceId}` | Admin, Dispatcher |

Lectura general: roles internos Admin/Dispatcher/Reader. Pedidos paginados de 50; clientes/horarios máximo 500;
tarifas 100; libro 1.000; exportación máximo 10.000 filas (rechaza excedente). Consultas temporales máximo 366 días.
Escalar paginación de catálogos/libro antes de superar estos límites; la UI no debe presentarse como exportación total.

`GET /orders/{id}` → `{order,quotes,history}`. `order` incluye version, estados, cargo, precio aceptado,
asignación, ETA original/actualizado, ventanas, aceptación y snapshot. Una cotización contiene desglose,
inputs originales, versión tarifaria, expiración y snapshot de condiciones.

`confirm` → `{version,quoteId,courierId,reservationEnd,availabilityConfirmed,coverageConfirmed,routeCompatible,acceptedBy}`.
La reserva se valida transaccionalmente. `availabilityConfirmed` obligatorio para Emergencia;
`coverageConfirmed` para B/C; `routeCompatible` siempre. No existen confirmaciones automáticas.

## Expedientes y rentabilidad
- `GET /cases?orderId=&status=&page=`: páginas de 50; `POST /cases` abre expediente y puede suspender un servicio activo.
- `GET/PUT /cases/{id}`: detalle/seguimiento con versión; `POST /cases/{id}/evidence` vincula archivos del mismo pedido.
- `POST /cases/{id}/compensation`: administrador, expediente resuelto, reembolso único y transaccional.
- `POST /ledger/{id}/reverse`: administrador, motivo obligatorio; asiento opuesto sin mutar el original.
- `GET/POST /orders/{id}/measurements`: mediciones finales; `supersedesId` debe ser la última versión para corregir.
- `GET /reports/profitability[.csv]?from=&to=`: cohorte por creación de pedido, movimientos asociados de toda su vida;
  métricas por hora/km opcionales según mediciones declaradas. Máximo 10.000 pedidos por exportación.

## Documentos legales (borradores)
- `GET/POST /legal/documents`: condiciones/privacidad inmutables, versión por tipo; creación solo administrador.
- `GET/POST /orders/{orderId}/legal`: listado/emisión de expediente con `orderVersion`, `termsId`, `privacyId`, `reason`.
- `GET /orders/{orderId}/legal/{id}/waybill`: descarga HTML imprimible, datos escapados, hash comprobado y acceso auditado.
- `POST /orders/{orderId}/legal/{id}/acceptance`: constancia interna con persona, método, evidencia del pedido y notas.
- `POST /orders/{orderId}/legal/{id}/challenges`: token aleatorio hexadecimal de 32 bytes generado por consumidor,
  vencimiento UTC máximo siete días. El servidor no devuelve ni almacena el secreto; conservarlo fuera de logs/URLs.
- `POST /legal/challenges/{id}/revoke`: versión y motivo; emitir otro token revoca el anterior del expediente.
- `GET /integrations/legal-acceptance/{challengeId}`: `Authorization: Bearer <token>`, acceso únicamente a esa versión.
- `POST` en esa misma ruta: `Idempotency-Key` UUID y `{dossierSha256, personName, termsAccepted, privacyAcknowledged}`.
  Autorización por token (sin cookie ni CSRF); huella exacta y ambos indicadores obligatorios. Reintentar con igual clave
  devuelve la constancia original. Otro intento después del uso se rechaza. Límite 60 solicitudes/minuto/IP.
  Identidad declarada, no firma certificada. El portal público sigue reservado y no se creó una pantalla de cliente.

## SignalR
Hub `/hubs/operations`, cookie interna autenticada. Evento `operations.changed {at}` invalida caché del consumidor.
Es una señal de recarga; puede perderse y no es una confirmación de negocio. La respuesta REST es autoritativa.

## Android y portal público: contratos propuestos, todavía NO disponibles
- Telemetría propuesta: `packages/contracts/telemetry.v1.schema.json`; eventos UUID por dispositivo, UTC,
  precisión/velocidad/rumbo, secuencia y pedido opcional. No publicar un endpoint hasta añadir identidad del dispositivo,
  autorización por repartidor/asignación, deduplicación persistente, manejo de eventos tardíos y detección real.
- Portal: identidad propia, aislamiento por cliente, cotización/aceptación con versión contractual aprobada;
  seguimiento con token limitado al pedido, expirable y revocable. Nunca dar roles internos a clientes.
- Evidencias: upload privado con límites MIME/tamaño, hash, versión, actor, autorización por recurso;
  descarga autenticada con auditoría ya implementados para roles internos. Android/portal deberán agregar políticas
  de propietario/asignación; no reutilizar roles internos. Ningún directorio público ni URLs permanentes.
- Navegación: `INavigationProvider.EstimateAsync` devuelve distancia/minutos/proveedor/hora. Sin proveedor,
  las estimaciones existentes son explícitamente manuales; no hay tráfico inferido.
