# PostgreSQL + PostGIS

Esquema autoritativo: migraciones EF en `backend/PriorityDelivery.Api/Persistence/Migrations`.
No mantener un segundo esquema SQL manual. `--migrate` aplica las migraciones explícitamente.

`OperationalGuards` añade inmutabilidad en base de datos para tarifas, cotizaciones, eventos,
movimientos, auditoría e idempotencia. Impide borrar pedidos y modificar el contrato aceptado.
Su reversión destructiva está deshabilitada. Use migraciones correctivas o restauración en otra base.

El rol que migra necesita crear extensiones y tablas. Compose usa un único rol local de desarrollo.
Antes de producción separar rol migrador y rol de aplicación sin DDL/TRUNCATE y sin permisos para desactivar triggers.

Pruebas de integración recrean únicamente `priority_delivery_test`, nunca la base operativa.
No hay clientes, repartidores ni pedidos de ejemplo en el bootstrap; solo roles, administrador solicitado y tarifa inicial.

Respaldos/restauración: `infrastructure/backup.ps1`, `infrastructure/restore.ps1` y `docs/ARCHITECTURE.md`.
