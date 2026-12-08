# Estado de implementación · 2026-12-07

Rama: `feature/foundation-admin`. Entrega parcial operativa de fase 1, **no lista para lanzamiento comercial**.

## Funciones implementadas y verificadas
| Bloque | Alcance real |
|---|---|
| Base | Monorepo, .NET 10, EF, migraciones PostgreSQL/PostGIS, React/TS, OpenAPI y SignalR |
| Seguridad inicial | Identity, cookies, CSRF, roles internos, bloqueo/límite de login, creación de usuarios |
| Tarifas/configuración | Cuatro modalidades, cálculo decimal desglosado, recargos/límites/márgenes versionados; snapshots inmutables |
| Clientes | Alta, consulta/búsqueda, edición, cuenta empresarial básica e inactivación |
| Repartidores | Alta/edición, estados declarados, capacidad, restricciones y asignación manual |
| Disponibilidad | Horarios explícitos, bloqueos, reservas al confirmar, exclusividad y prevención concurrente de sobreasignación |
| Cobertura | Polígonos PostGIS, niveles, modos, horarios y confirmación manual B/C |
| Pedidos | Solicitud, edición previa, cotización, programación, confirmación, transiciones, incidencia/devolución/cancelación, historial, ETA original/actualizado y ventanas |
| Mercancía básica | Declaración, peso, dimensiones, valor, estado exterior, precinto; límites por envío y acumulado |
| Custodia y evidencias | PNG/JPEG/PDF privados, integridad SHA-256, descarga auditada por pedido, códigos vencibles de un uso y constancias obligatorias por etapa |
| Vehículos | Perfiles, capacidad física, asignación, odómetro, combustible, mantenimiento, costos e historial; bloqueos al confirmar e incidencias por avería |
| Finanzas iniciales | Libro inmutable de ingresos/costos/reembolsos, asociación opcional a pedido |
| Dashboard/reportes | Métricas de registros reales, demanda horaria, cumplimiento de entrega, solicitudes perdidas, CSV filtrable por fechas en API |
| Auditoría | Antes/después y actor transaccionales, historial inmutable, protección DB de contratos aceptados |
| Panel | Formularios/API reales, filtros, estados vacíos/error/carga, claro/oscuro, responsive, tema reutilizable |
| Recuperación | pg_dump/pg_restore real a base nueva verificado; scripts Compose y procedimiento documentados |

## Evidencias ejecutadas
- Backend actualizado (Debug): **45 pruebas aprobadas**, 0 fallidas, 0 omitidas; 30 de dominio + 15 de integración PostgreSQL/PostGIS. La última verificación Release anterior fue de 41 pruebas.
- Frontend: TypeScript/build Vite correctos y **4 pruebas Vitest aprobadas**.
- Navegador: **3 pruebas Playwright aprobadas** en Chromium, API y PostgreSQL reales; incluye confirmación, evidencia privada, código de custodia y gasto de vehículo. Capturas claro/oscuro/móvil inspeccionadas en la base inicial.
- PostgreSQL portable 17.12, PostGIS 3.7.0; SDK local 10.0.404. Dependencias .NET 10.0.15 / Npgsql 10.0.4.
- Respaldo/restauración: conteos de pedidos, clientes, cotizaciones y auditoría coincidentes; PostGIS operativo en base restaurada.
- Vite emite dos avisos de anotaciones PURE en la dependencia SignalR; no impiden compilación.
- Docker no está instalado: **no se ejecutó el stack Compose ni sus scripts de respaldo**. Imagen PostGIS `17-3.7` verificada en registro.

## Pendiente por módulo
- Clientes: múltiples contactos/direcciones, historial dedicado en UI y gestión empresarial ampliada.
- Repartidores/disponibilidad: horarios recurrentes, edición/cancelación auditable de reservas/bloqueos,
  reasignación y ampliación de capacidad con revalidación contractual.
- Rutas: proveedor real de navegación/tráfico, posición del repartidor y evaluación algorítmica de compatibilidad/seguridad/rentabilidad.
- GPS: recepción autenticada, almacenamiento, detección de detenciones/desvíos/aproximación/pérdida/restablecimiento, deduplicación y notificación durable.
- Custodia: almacenamiento y constancias implementados; falta vincular el expediente legal y análisis antimalware antes de producción.
- Legal: versiones de documentos, carta de porte, privacidad y aceptación electrónica profesionalmente validada.
- Incidencias/reclamaciones: hoy solo estado/historial; faltan expedientes de causas, responsables, evidencia, resoluciones y compensaciones.
- Finanzas: conciliación/correcciones, rentabilidad por pedido/hora/km, costos de vehículo, cuentas y futura integración tributaria.
- Seguridad: MFA, revocación/recuperación/cambio de contraseñas, acceso por recurso externo, rol DB sin DDL, claves cifradas y hardening productivo.
- Reportes/configuración: más reportes, filtros UI de dashboard/CSV, paginación completa de catálogos, notificaciones y ajustes generales separados.
- Android y portal público: únicamente directorios y contratos propuestos, conforme al alcance solicitado.

## Bloqueos reales y límites
- Docker ausente; validar Compose en un equipo con motor instalado.
- Faltan proveedor/credenciales de mapas y decisiones de almacenamiento/notificaciones; no se contrataron servicios.
- Límites físicos, seguro, impuestos y contratos requieren validación externa antes de operar comercialmente.
- Geografía, horarios y distancias deben ser ingresados/verificados por el operador; no se precargaron polígonos oficiales supuestos.
- Catálogos/libro tienen límites explícitos de consulta; no asumir escala masiva. API interna, sin acceso de clientes ni dispositivos.
- `.local` contiene exclusivamente desarrollo y registros E2E identificados. No subirlo a Git.

## Punto exacto de continuación
**Trabajo activo: completar el resto del objetivo original, sin detenerse en este bloque.**
Próximo bloque: incidencias/reclamaciones, evidencias vinculadas, causas, responsables, resoluciones y compensaciones
con movimiento financiero único. Después: expediente legal, seguimiento GPS, rutas, contactos/horarios y reportes/configuración.
Custodia y vehículos ya tienen migraciones aplicadas en desarrollo y verificación real.

No ampliar el flujo comercial ni afirmar cumplimiento legal hasta resolver la lista pendiente.
