# Arquitectura

## Decisiones
- Monolito modular .NET 10 LTS, EF Core 10, Npgsql, PostgreSQL 17 + PostGIS.
  .NET 8 instalado originalmente ya terminó soporte según la [política oficial](https://dotnet.microsoft.com/en-us/platform/support/policy).
- `Domain`: reglas puras y entidades; `Persistence`: EF, migraciones y auditoría;
  `Modules`: casos de uso REST; `Program`: composición, seguridad y arranque.
  Un solo despliegue y una base; no microservicios, mediadores ni colas externas.
- React/TypeScript/Vite; tema compartido en `packages/ui`. Panel servido en mismo origen que API por Nginx;
  Vite usa proxy local durante desarrollo. Sin CORS abierto ni tokens en localStorage.
- SourceLink deshabilitado: este repositorio usa objetos Git SHA-256, todavía incompatibles con su proveedor GitHub.
- Los instantes se normalizan a microsegundos para que respuestas y persistencia PostgreSQL coincidan.

## Transacciones y consistencia
Toda escritura operativa pasa por `Commands`: valida entrada, abre transacción, obtiene advisory lock transaccional
PostgreSQL, comprueba idempotencia por actor+UUID y hash de solicitud, aplica cambios/auditoría y guarda respuesta.
Una clave repetida con cuerpo/ruta diferentes devuelve 409. `Version` es token optimista, comparado antes de operar.
Solicitudes que contienen contraseñas usan verificador PBKDF2 con sal para idempotencia; nunca SHA rápido de credenciales.
Un bloqueo global serializa decisiones de capacidad entre instancias; apropiado para la operación inicial.
Evolucionar a bloqueos por repartidor/pedido solo con pruebas de aislamiento equivalentes.

Eventos, cotizaciones, tarifas, publicaciones de tarifas, libro y auditoría son append-only tanto en EF como con triggers PostgreSQL.
El contrato aceptado y sus ventanas quedan protegidos por trigger. La API no ofrece borrado de pedidos.
Los hashes no reemplazan controles de acceso ni convierten la aceptación interna en firma jurídica.

## Seguridad
Identity con hash de contraseña, roles Admin/Dispatcher/Reader, bloqueo tras 5 intentos y límite de login
10/min/IP (100/min solo en el host `Testing`, para aislar la suite compartida). Cookie HttpOnly, SameSite
Strict, 8 h sin renovación deslizante; el security stamp se valida en
cada solicitud para que una baja, cambio de rol o contraseña invalide sesiones anteriores inmediatamente.
Anti-CSRF obligatorio en escrituras, incluido login. Cookie Secure fuera de Development/Testing.
Los administradores pueden crear, cambiar rol, desactivar y reactivar usuarios; no pueden cambiar su propia
cuenta y siempre debe quedar un administrador activo. El cambio de contraseña exige la anterior y fuerza
reingreso. TOTP es opcional por usuario; el ingreso exige su código después de validar contraseña. La clave
de alta se devuelve una vez y la respuesta guardada para reintentos se redacta.
Datos operativos: lectura interna por roles; configuración, auditoría, usuarios y finanzas se restringen a Admin.
El portal público y Android necesitarán políticas por propietario/asignación; no deben reutilizar las políticas internas.
Las evidencias se sirven únicamente por descarga autenticada del pedido, como adjuntos binarios con `nosniff` y CSP.
Se permite PNG/JPEG/PDF comprobando firma y límite de 2 MiB; esto no sustituye un análisis antimalware.
No hay enlaces públicos, usuarios de ejemplo ni credenciales en Git.

Compose se limita a localhost y Development. **No es configuración de producción.** Pendientes: HTTPS real,
recuperación de contraseña por un canal autorizado, códigos de respaldo TOTP y política MFA por rol, identidad
de dispositivos, rol DB sin DDL, cifrado/protección de claves Data Protection, análisis antimalware, monitoreo,
retención de datos y revisión de seguridad independiente. El validador de stamp consulta Identity en cada
solicitud; revisar el costo de esa política antes de escalar el panel.

## Almacenamiento privado y custodia
`IPrivateEvidenceStore` desacopla el almacén. La implementación inicial usa PostgreSQL bytea y metadatos separados:
archivo y auditoría se confirman en la misma transacción, y el respaldo de base incluye los originales.
La API comprueba pertenencia al pedido, valida SHA-256 al descargar y registra cada descarga.
Triggers protegen evidencias, blobs, constancias y movimientos de vehículos de modificación/borrado.
No almacenar archivos grandes ni escalar este proveedor indefinidamente: el límite actual es 2 MiB por evidencia.
Los códigos de custodia usan PBKDF2; los intentos fallidos se confirman transaccionalmente y se bloquean al quinto.

## Tiempo real
SignalR `/hubs/operations`, autenticado, emite `operations.changed` después del commit. Solo contiene hora de invalidación,
sin información personal. La UI vuelve a consultar al reconectar, al enfocar y cada minuto.
SignalR no es un canal durable. Los avisos GPS se persisten y deduplican transaccionalmente en `TrackingNotices`,
con acuse personal independiente; SignalR solo avisa que deben recargarse. No hay entrega externa ni simulación GPS.

## Migraciones y recuperación
Migración explícita con `--migrate`; bootstrap explícito con variables de entorno. Nunca migrar implícitamente
al arrancar cada réplica. No editar migraciones aplicadas en bases compartidas.
Compose conserva datos y claves en volúmenes. No ejecutar `down -v` si se desea conservarlos.

Respaldo local: `./infrastructure/backup.ps1`, formato pg_dump custom + SHA256. Guardar copia cifrada fuera
del equipo, restringir accesos y definir retención/RPO/RTO antes del lanzamiento. El script no programa backups.
Restauración: `./infrastructure/restore.ps1 -BackupFile <dump> -NewDatabase priority_restore_<nombre>`.
Valida checksum, crea base nueva y falla si existe; nunca limpia la base operativa.
Verificar `postgis_full_version()`, migraciones, conteos por tabla, cotizaciones aceptadas y acceso de prueba
antes de cambiar `ConnectionStrings__Database`. Conservar originales y registrar la maniobra.
Respaldar además las claves Data Protection si se necesita conservar sesiones (o invalidarlas deliberadamente).

## Integraciones
`INavigationProvider`, `IMapProvider` e `ITrafficProvider` separan los proveedores externos; no tienen implementaciones ficticias.
Telemetría usa credencial de dispositivo, identidad de repartidor y autorización de pedido. Raw events inmutables,
estado derivado persistido por pedido, secuencia/UUID deduplicados y reloj de captura distinguido del de recepción.
El watchdog de ubicación comparte bloqueo transaccional con las operaciones; reiniciarlo no duplica avisos.
La distancia al corredor usa proyección local métrica (operación salvadoreña), con tolerancia de precisión.
OpenAPI describe rutas y solicitudes. Los detalles de consumidores y pendientes están en [API_CONTRACTS](API_CONTRACTS.md).
