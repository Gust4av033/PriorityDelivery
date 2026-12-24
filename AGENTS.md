# Priority Delivery

## Trabajo en este repositorio
- Principio: vendemos prioridad, disponibilidad y capacidad de respuesta.
- Monolito modular ASP.NET Core / EF Core / PostgreSQL + PostGIS; React + TypeScript.
- Mantener cambios verticales: persistencia, API, administración y pruebas.
- Fuente de reglas: `docs/BUSINESS_RULES.md`; avance y siguiente paso: `docs/IMPLEMENTATION_STATUS.md`.
- Dinero con `decimal`, USD; instantes UTC y operación America/El_Salvador.
- No confirmar sin capacidad ni mutar tarifas o condiciones ya aceptadas.
- Escrituras operativas con concurrencia, idempotencia y auditoría transaccional.
- Nunca borrar pedidos, contratos, historial o auditoría mediante CRUD genérico.
- No secretos ni datos personales de producción en Git. No datos ficticios fuera de pruebas.
- No producción, servicios de pago ni pedidos comerciales durante esta fase.
- Documentos legales son borradores pendientes de validación profesional.
- No fingir integraciones de mapas, facturación, GPS ni resultados de pruebas.
- Ejecutar `dotnet test PriorityDelivery.slnx` y `pnpm --dir apps/admin-web check`.
- Pruebas PostgreSQL: `PRIORITY_TEST_DATABASE` debe señalar una base desechable cuyo nombre termine en `_test`.
- No declarar verificado un bloque sin ejecutar sus pruebas. Registrar bloqueos concretos.
