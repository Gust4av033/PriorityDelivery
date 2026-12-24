# Estado de implementación · 2026-12-16

Rama: `feature/foundation-admin`. La fase 1 tiene una entrega interna extensa y verificable; **no está lista para lanzamiento comercial**.

## Implementado

| Bloque | Alcance verificado |
|---|---|
| Base | Monorepo, ASP.NET Core .NET 10, EF Core, PostgreSQL/PostGIS, React/TypeScript, OpenAPI, SignalR y migraciones explícitas |
| Seguridad interna | Identity, cookies HttpOnly, CSRF, bloqueo y límite de login, roles, sesiones revocables por security stamp, alta/rol/baja/reactivación auditable, protección del último administrador, cambio de contraseña y TOTP configurable con desafío en login |
| Clientes | Alta de personas y empresas con revisión de coincidencias, contactos y direcciones con coordenadas, preferencias de recolección y entrega e historial navegable desde el perfil. La nueva solicitud reutiliza el directorio y conserva los bloques editados al cambiar de cliente. |
| Repartidores | Perfil, capacidad, restricciones, vehículo, búsqueda/paginación e historial de pedidos navegable |
| Disponibilidad | Horarios puntuales/recurrentes, edición y cancelación con motivo e historial; reservas, extensión/reasignación y revalidación de capacidad/ruta/vehículo/custodia |
| Tarifas/cobertura | Cuatro modalidades, precios `decimal`, borradores con autor/motivo, publicación explícita con vigencia y referencias, snapshots históricos, desglose por concepto/cantidad/tarifa/cálculo, separación de precios/recargos, límites de mercancía y parámetros GPS, reglas y zonas PostGIS; confirmaciones extraordinarias manuales |
| Pedidos/custodia | Ciclo, cotización, concurrencia, historial, ETA/ventanas, evidencias privadas, hash SHA-256 y constancias obligatorias por etapa |
| Flota/incidencias | Capacidad física, mantenimiento, combustible/gastos, expedientes, evidencias, resoluciones, compensaciones y rentabilidad auditable |
| Legal/rutas/GPS | Expedientes y carta imprimible en borrador, aceptación técnica limitada, rutas manuales verificadas, recepción autenticada de telemetría y avisos durables |
| Finanzas/reportes | Libro inmutable, reversiones, rentabilidad y CSV; dashboard e informes con filtros por intervalo y demanda horaria |
| Administración web | Modo claro/oscuro, responsive, formularios conectados a datos reales, estados de carga/error/vacío, catálogos paginados y búsqueda |
| Recuperación | Scripts `pg_dump`/restauración y procedimiento; respaldo y restauración real a una base nueva se verificaron previamente |

Android y el portal público del cliente tienen directorios/contratos preparados; sus interfaces siguen fuera de esta fase.

## Verificación ejecutada

- `dotnet build PriorityDelivery.slnx`: Debug correcto, cero advertencias y errores.
- `dotnet test PriorityDelivery.slnx`: **72 pruebas aprobadas**, cero fallidas y omitidas; incluye PostgreSQL/PostGIS real en `priority_delivery_test`.
- `pnpm --dir apps/admin-web check`: TypeScript y Vite correctos; **8 pruebas Vitest aprobadas**. Vite avisa de dos anotaciones PURE en SignalR, sin afectar el build.
- Playwright: **6 flujos aprobados** en Chromium contra API y PostgreSQL de desarrollo; incluye cliente/pedido/custodia, horarios, accesos, contraseña/TOTP, GPS, historial de repartidor, vehículos y finanzas.
- .NET SDK portable 10.0.404, PostgreSQL portable 17.12 y PostGIS 3.7.0 disponibles localmente.

## Pendiente antes de una operación real

- Proveedores operativos: falta definir si el directorio cubrirá talleres y combustible, mensajeros subcontratados u otro tipo de proveedor. El módulo de vehículos ya registra gastos y mantenimiento.

- Recuperación de contraseñas: falta un canal de correo/notificación autorizado; por ahora un usuario con sesión cambia su contraseña y un administrador gestiona accesos.
- Recuperación TOTP/códigos de respaldo y política obligatoria de MFA por rol; el alta TOTP actual es opcional y requiere conservar la clave en un autenticador del usuario.
- Endurecimiento de producción: HTTPS/configuración de cookies, rol PostgreSQL sin DDL, protección/cifrado de claves Data Protection, antimalware para adjuntos, monitoreo y revisión independiente.
- Configuración general adicional y reportes que exceden dashboard, libro, pedidos y rentabilidad ya disponibles.
- Proveedor real de mapas/navegación/tráfico y canales externos de notificación. No hay resultados simulados; geometría y navegación actual son verificadas por un operador.
- Pruebas GPS de campo y aplicación Android; autorización por propietario para el futuro portal público.
- Validación profesional de documentos, identidad/aceptación legal, límites físicos, seguros, impuestos y operación nacional extraordinaria.
- Docker no está instalado en este entorno: el stack Compose y sus scripts no se ejecutaron aquí.

## Límites y siguiente tarea

No se desplegó a producción ni se procesaron pedidos comerciales. `.local` contiene solo desarrollo/pruebas y no debe versionarse. La geografía, distancias y fuentes operativas las ingresa/verifica el operador.

Siguiente tarea recomendada: definir el canal y procedimiento seguro de recuperación de cuenta y los requisitos de operación MFA por rol; después validar Compose en un equipo con Docker, integrar proveedores autorizados y ejecutar revisión legal/física/seguridad antes de cualquier lanzamiento.
