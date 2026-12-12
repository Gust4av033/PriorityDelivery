# Estado de implementación · 2026-12-12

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
| Incidencias/reclamaciones | Expedientes paginados por pedido/estado, causa, responsable, evidencias vinculadas, resolución, historial y compensación única |
| Documentación legal técnica | Condiciones/privacidad versionadas, expediente inmutable por pedido, carta de porte imprimible, constancias con evidencia y aceptación por token limitado; todo permanece borrador |
| GPS y avisos | Ingreso autenticado por dispositivo/repartidor, raw events inmutables, detectores por precisión/continuidad/etapa, pérdida/restablecimiento y avisos durables con acuse personal |
| Rutas | Geometrías manuales verificadas, evaluación de ubicación/capacidad/ventana/exclusividad/seguridad/margen, historial y revaloración preservando contrato; interfaces de proveedores externos |
| Finanzas | Libro inmutable, reversiones auditables, costos de vehículo, compensaciones y rentabilidad por pedido/hora/km con mediciones declaradas versionadas |
| Dashboard/reportes | Métricas de registros reales, demanda horaria, cumplimiento de entrega, solicitudes perdidas, CSV filtrable por fechas en API |
| Auditoría | Antes/después y actor transaccionales, historial inmutable, protección DB de contratos aceptados |
| Panel | Formularios/API reales, filtros, estados vacíos/error/carga, claro/oscuro, responsive, tema reutilizable |
| Recuperación | pg_dump/pg_restore real a base nueva verificado; scripts Compose y procedimiento documentados |

## Evidencias ejecutadas
- Backend actualizado (Debug): **58 pruebas aprobadas**, 0 fallidas, 0 omitidas; 33 de dominio + 25 de integración PostgreSQL/PostGIS. La última verificación Release anterior fue de 41 pruebas.
- Frontend: TypeScript/build Vite correctos y **4 pruebas Vitest aprobadas**.
- Navegador: **4 pruebas Playwright aprobadas** en Chromium, API y PostgreSQL reales; incluye confirmación, custodia, expedientes/compensaciones, reversión, documentos/carta/aceptación, ruta, recepción GPS, aviso/acuse y alta/revocación de dispositivo. Capturas claro/oscuro/móvil inspeccionadas en la base inicial.
- PostgreSQL portable 17.12, PostGIS 3.7.0; SDK local 10.0.404. Dependencias .NET 10.0.15 / Npgsql 10.0.4.
- Respaldo/restauración: conteos de pedidos, clientes, cotizaciones y auditoría coincidentes; PostGIS operativo en base restaurada.
- Vite emite dos avisos de anotaciones PURE en la dependencia SignalR; no impiden compilación.
- Docker no está instalado: **no se ejecutó el stack Compose ni sus scripts de respaldo**. Imagen PostGIS `17-3.7` verificada en registro.

## Pendiente por módulo
- Clientes: múltiples contactos/direcciones, historial dedicado en UI y gestión empresarial ampliada.
- Repartidores/disponibilidad: horarios recurrentes, edición/cancelación auditable de reservas/bloqueos,
  reasignación y ampliación de capacidad con revalidación contractual.
- Rutas: conectar un proveedor externo real de mapas/navegación/tráfico; mientras tanto se exige información verificada por operador.
- GPS: pruebas de campo con dispositivo físico e integración Android futura; el ingreso y procesamiento están implementados y verificados con telemetría de prueba.
- Custodia: almacenamiento, constancias y expediente legal implementados; análisis antimalware pendiente antes de producción.
- Legal: validación profesional de textos, identidad, firma y validez de los mecanismos de aceptación. El flujo técnico permanece en modo borrador.
- Finanzas: futura integración tributaria externa. Las mediciones actuales son declaraciones operativas con fuente, no telemetría automática; no incluye conciliación bancaria.
- Seguridad: MFA, revocación/recuperación/cambio de contraseñas, acceso por recurso externo, rol DB sin DDL, claves cifradas y hardening productivo.
- Reportes/configuración: más reportes, filtros UI de dashboard/CSV, paginación completa de catálogos, notificaciones y ajustes generales separados.
- Android y portal público: únicamente directorios y contratos propuestos, conforme al alcance solicitado.

## Bloqueos reales y límites
- Docker ausente; validar Compose en un equipo con motor instalado.
- Faltan proveedor/credenciales de mapas y canales externos de notificación; no se contrataron servicios. Evidencias privadas en PostgreSQL y avisos durables en panel ya operativos.
- Límites físicos, seguro, impuestos y contratos requieren validación externa antes de operar comercialmente.
- Geografía, horarios y distancias deben ser ingresados/verificados por el operador; no se precargaron polígonos oficiales supuestos.
- Catálogos/libro tienen límites explícitos de consulta; no asumir escala masiva. Acceso externo limitado a aceptación de un expediente o telemetría autenticada por dispositivo; sin portal público general.
- `.local` contiene exclusivamente desarrollo y registros E2E identificados. No subirlo a Git.

## Punto exacto de continuación
**Trabajo activo: completar el resto del objetivo original, sin detenerse en este bloque.**
Próximo bloque: contactos/direcciones e historial de clientes, gestión auditable de horarios/bloqueos y capacidad.
Después: filtros/reportes/configuración general, ciclo de vida de accesos y verificación final de fase 1.
Custodia, vehículos, expedientes, rentabilidad, documentación legal, GPS y rutas tienen migraciones aplicadas en desarrollo y verificación real.

No ampliar el flujo comercial ni afirmar cumplimiento legal hasta resolver la lista pendiente.
