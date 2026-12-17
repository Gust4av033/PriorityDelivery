# Contratos de integración

Base `/api`. JSON camelCase, enums como strings, UUID, fechas ISO 8601 UTC terminadas en `Z`, USD.
No calcular precios definitivos en consumidores JavaScript: el backend usa decimal y guarda el resultado.
OpenAPI autenticado: `GET /openapi/v1.json` (Admin). `packages/contracts` reserva esquemas futuros.

## Seguridad y escrituras internas
1. `GET /api/auth/csrf` devuelve `{token}` y cookie antiforgery.
2. `POST /api/auth/login {email,password}` con `X-CSRF-TOKEN` y cookies del mismo origen.
   Si devuelve `twoFactorRequired`, enviar `POST /api/auth/login/twofactor {code}` con el código de seis dígitos.
3. Volver a obtener CSRF después del reto final (cambió la identidad). `GET /auth/me` devuelve id, email, roles y `twoFactorEnabled`.
4. Toda escritura de negocio: `Idempotency-Key: <UUID nuevo>` y `X-CSRF-TOKEN`.
   Reintentar la **misma solicitud** con la misma clave ante error de red; cuerpo diferente requiere clave nueva.
5. Mutaciones de entidades existentes incluyen `version` recibida. 409 exige recargar y revisar.
6. `POST /auth/logout` invalida cookie. Nunca guardar contraseña/token de sesión en localStorage.
7. `POST /auth/password {currentPassword,newPassword}` exige la contraseña actual y cierra sesiones anteriores.
   `POST /auth/2fa/setup {}` entrega una clave TOTP solo en la primera respuesta; un reintento con la misma clave
   de idempotencia devuelve únicamente `{setupKeyIssued:true}`. `POST /auth/2fa/enable {code}` activa el reto.
   `POST /auth/2fa/disable {currentPassword,code}` lo desactiva con ambos factores. No hay recuperación TOTP
   ni códigos de respaldo; conserva la clave de alta en un autenticador seguro.

Errores: ProblemDetails con `title`, `status`, ocasional `traceId`; 400 regla/validación/CSRF, 401 sesión,
403 rol, 404 recurso, 409 versión/idempotencia, 429 frecuencia, 500 error interno sin datos sensibles.
401/403 también pueden tener cuerpo vacío, según middleware de autenticación.

## Recursos implementados
| Ruta | Operaciones | Permiso de escritura |
|---|---|---|
| `/customers` | GET búsqueda `q`; con `page` entrega 50 resultados y `total`; POST; PUT `/{id}` | Admin, Dispatcher |
| `/couriers` | GET; con `page` entrega 50 resultados y `total`; POST; PUT `/{id}` | Admin, Dispatcher |
| `/availability` | GET (`courierId`), POST horario/bloqueo, PUT `/{id}` con motivo | Admin, Dispatcher |
| `/availability/recurring` | POST serie de días y horas locales, limitada a 90 días | Admin, Dispatcher |
| `/coverage` | GET, POST; PUT `/{id}` | Admin |
| `/tariffs` | GET historial con estado/trazabilidad; POST borrador inactivo; POST `/{id}/publish` publicación explícita | Admin |
| `/orders` | GET (`q`, `status`, `customerId`, `page`), POST; GET/PUT `/{id}` | Admin, Dispatcher |
| `/orders/{id}/quotes` | POST `{version,tariffVersionId,inputs}` | Admin, Dispatcher |
| `/orders/{id}/transition` | POST `{version,status,note,lostRequest}` | Admin, Dispatcher |
| `/orders/{id}/confirm` | POST asignación/aceptación manual | Admin, Dispatcher |
| `/orders/{id}/eta` | POST `{version,eta,reason}` | Admin, Dispatcher |
| `/ledger` | GET (`from`,`to`), POST movimiento | Admin |
| `/dashboard` | GET (`from`,`to`) | Solo lectura |
| `/reports/orders.csv` | GET (`from`,`to`) | Solo lectura |
| `/audit` | GET (`entityId`) últimos 200 | Admin también para lectura |
| `/users` | GET búsqueda `q` y página de 50; POST usuario/rol; PUT `/{id}/access` con `concurrencyStamp`, rol y activo | Admin |
| `/vehicles` | GET, POST; GET/PUT `/{id}` | Admin, Dispatcher |
| `/vehicles/{id}/logs` | POST lectura, combustible, mantenimiento o gasto; costo vinculado transaccionalmente | Admin, Dispatcher |
| `/couriers/{id}/vehicle` | POST `{version,vehicleId}` | Admin, Dispatcher |
| `/orders/{id}/custody` | GET evidencias, constancias y desafíos sin códigos | Solo lectura |
| `/orders/{id}/evidence` | POST `{fileName,contentType,content,description}`, contenido base64, máximo 2 MiB | Admin, Dispatcher |
| `/orders/{id}/evidence/{evidenceId}/download` | GET adjunto privado y auditoría de descarga | Solo lectura |
| `/orders/{id}/custody/challenges` | POST `{stage,code,expiresAt}` | Admin, Dispatcher |
| `/orders/{id}/custody/receipts` | POST `{version,challengeId,code,personName,exteriorCondition,notes,evidenceId}` | Admin, Dispatcher |

`PUT /users/{id}/access` no permite editar la propia sesión, exige conservar un administrador activo y audita rol/estado;
la baja y los cambios de rol invalidan las sesiones existentes. Los catálogos mantienen la respuesta-array antigua
cuando no se especifica `page`; la interfaz de administración usa el contrato paginado.

## Directorios, capacidad y reservas

- `GET /customers/{id}/details`: ficha, contactos, direcciones y conteo. `POST/PUT /customers/{id}/contacts/{contactId}`
  y `POST/PUT /customers/{id}/addresses/{addressId}` son escrituras idempotentes; inactivar conserva historial.
- `GET /couriers/{id}/orders?page=`: historial de servicios paginado, sin borrar pedidos.
- `POST /availability/recurring`: `courierId`, fechas locales, horas, días de semana y descripción; intervalos nocturnos
  terminan al día siguiente. `PUT /availability/{id}` cambia o cancela con versión/motivo y conserva la serie anterior.
- `POST /orders/{id}/reservation`: extensión o reasignación; requiere revisar ruta/condiciones y revalida capacidad,
  horario, bloqueos, vehículo, peso/valor, compromisos y etapa de custodia. No permite cambiar repartidor tras custodia.

Lectura general: roles internos Admin/Dispatcher/Reader. Pedidos paginados de 50; clientes/horarios máximo 500;
tarifas 100; libro 1.000; exportación máximo 10.000 filas (rechaza excedente). Consultas temporales máximo 366 días.
Escalar paginación de catálogos/libro antes de superar estos límites; la UI no debe presentarse como exportación total.

`GET /orders/{id}` → `{order,quotes,history}`. `order` incluye version, estados, cargo, precio aceptado,
asignación, ETA original/actualizado, ventanas, aceptación y snapshot. Una cotización contiene desglose,
inputs originales, versión tarifaria, expiración y snapshot de condiciones.

## Tarifas, publicación y desglose

- `GET /tariffs` devuelve hasta 100 versiones descendentes con `id`, `version`, `name`, `createdAt`,
  `createdBy`, `reason`, `status`, `isActive`, `rules` y `publication`. `status` es `Draft`, `Scheduled`,
  `Active` o `Superseded`. `isActive` identifica la publicación más reciente con `effectiveFrom <= ahora`;
  solo puede haber una versión activa.
- `POST /tariffs {name,rules,reason}` crea una versión inmutable en estado `Draft`. No se usa para cotizar
  hasta publicarla; crear no activa ni reemplaza la tarifa vigente.
- `POST /tariffs/{id}/publish {effectiveFrom,reason,reviewReference?,approvalReference?}` publica una sola vez
  la versión. `effectiveFrom` debe ser UTC; si es futura, la versión queda `Scheduled`. Cada publicación
  registra `publishedBy`, `effectiveFrom`, `reason`, referencias opcionales y `createdAt`. Las referencias se
  conservan tal como se envían y no implican validación legal.
- `POST /orders/{id}/quotes` exige una versión publicada y vigente. Una versión sin publicar, programada o
  histórica se rechaza para nuevas cotizaciones; las cotizaciones y pedidos existentes conservan sus reglas y
  montos. La cotización guarda `tariffName`, `createdAt` (momento de fijación), `expiresAt`, reglas, cargo,
  zonas y publicación en el snapshot de condiciones.
- `price.lines[]` expone `code`, `amount`, `concept`, `quantity`, `unit`, `rate` y `calculation` cuando existen
  datos. `price.subtotal`, `price.tax`, `price.total` y `price.taxRate` se guardan con la cotización; los
  snapshots históricos sin metadatos siguen siendo legibles. El impuesto se calcula sobre el subtotal
  redondeado y una tasa 0 no significa exención.
- El consumidor no recalcula precios: presenta los importes persistidos. Las distancias, tiempos y minutos de
  navegación son ingresados y verificados manualmente por el operador; no hay proveedor de navegación conectado.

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

## GPS y rutas disponibles para integración
- `GET/POST /tracking/devices`, `POST /tracking/devices/{id}/revoke`: lectura interna; alta/revocación administrativa.
  Token hexadecimal de 32 bytes aleatorios, generado por consumidor y almacenado solo como hash.
- `POST /integrations/telemetry/{deviceId}`: esquema `packages/contracts/telemetry.v1.schema.json`, Bearer y
  `Idempotency-Key` UUID, sin cookie ni CSRF. Identidad vinculada al repartidor; pedido opcional debe estar asignado
  y activo. Se procesa para todos los servicios activos del repartidor. Secuencia persistente por dispositivo.
  Captura hasta 24 h atrás/30 s adelante; >2 min o fuera de orden se conserva como tardía sin alterar detección viva.
  Límite 300 solicitudes/minuto/IP. Conservar UUID y cuerpo para reintentar; `duplicate` identifica recepción previa.
- `GET /orders/{id}/tracking`: último estado y hasta 200 avisos; `GET /notifications?unread=&page=`: páginas de 50.
- `POST /notifications/{id}/acknowledge`: lectura personal durable; no cambia la constancia ni envía mensajes externos.
- `GET /orders/{id}/route-evaluation?courierId=`: posición, capacidad y compromisos; la confirmación revalida capacidad.
- `GET/POST /orders/{id}/routes`: geometría `[lng,lat]`, estimaciones y revisión manual; historial inmutable,
  guarda evaluación y revalida versión, ventana, exclusividad, vehículo, ubicación y margen.

## Android y portal público: interfaces reservadas
- Portal: identidad propia, aislamiento por cliente, cotización/aceptación con versión contractual aprobada;
  seguimiento con token limitado al pedido, expirable y revocable. Nunca dar roles internos a clientes.
- Evidencias: upload privado con límites MIME/tamaño, hash, versión, actor, autorización por recurso;
  descarga autenticada con auditoría ya implementados para roles internos. Android/portal deberán agregar políticas
  de propietario/asignación; no reutilizar roles internos. Ningún directorio público ni URLs permanentes.
- Navegación: `INavigationProvider`, `IMapProvider` e `ITrafficProvider` son contratos desacoplados. Sin proveedor,
  las estimaciones y geometrías existentes son explícitamente manuales; no hay tráfico inferido.
