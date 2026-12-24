# Priority Delivery

Administración interna de mensajería prioritaria en El Salvador. Monolito modular ASP.NET Core 10,
EF Core, PostgreSQL/PostGIS y React/TypeScript. **Base funcional de fase 1; todavía no habilitada para uso comercial.**

## Ejecución local con Docker Compose
Requisitos: Docker con Compose v2. Copiar `.env.example` a `.env` y completar `POSTGRES_PASSWORD`,
`ADMIN_EMAIL` y `ADMIN_PASSWORD` (12+ caracteres, mayúscula, minúscula, número y símbolo).
Usar contraseñas locales nuevas, sin punto y coma en la contraseña PostgreSQL del ejemplo de Compose.

```powershell
Copy-Item .env.example .env
# Editar .env antes de continuar.
docker compose --env-file .env -f infrastructure/compose.yaml up --build -d
```

Abrir http://localhost:8080. El proceso `migrate` aplica migraciones y crea el administrador y la tarifa inicial.
No crea clientes, repartidores, zonas ni pedidos de ejemplo. Los datos quedan en volúmenes.
`docker compose --env-file .env -f infrastructure/compose.yaml down` detiene sin eliminar volúmenes.

## Entorno de este workspace, sin Docker
Se prepararon SDK .NET 10.0.404 y PostgreSQL 17.12 + PostGIS 3.7 en `.tools/`, ignorado por Git.
La base escucha exclusivamente en `127.0.0.1:55432`. Configuración y credenciales locales generadas:
`.local/development.json` (no versionado). Los registros E2E están identificados como pruebas en la base de desarrollo.

Si PostgreSQL está detenido, iniciarlo desde la raíz:
```powershell
$env:PATH = "$PWD/.tools/postgres/pgsql/bin;$env:PATH"
& ./.tools/postgres/pgsql/bin/pg_ctl.exe -D "$PWD/.local/pgdata" -l "$PWD/.local/postgres.log" -o '-h 127.0.0.1 -p 55432' start
```

En dos terminales:
```powershell
# Terminal 1: carga la configuración local y ejecuta API en 5080.
./infrastructure/dev-api.ps1
# Terminal 2: panel en 5173.
pnpm install --frozen-lockfile
pnpm dev
```

Abrir http://127.0.0.1:5173 e ingresar con el correo y contraseña del archivo local.
No ejecutar otra instancia si estos puertos ya están atendiendo la aplicación.
Para detener PostgreSQL: `./.tools/postgres/pgsql/bin/pg_ctl.exe -D "$PWD/.local/pgdata" stop`.
No versionar `.tools`, `.local`, respaldos ni credenciales.

## Instalación nativa en otro equipo
Requisitos: SDK .NET 10.0.404, Node 24, pnpm 11.25.0 y PostgreSQL 17 con PostGIS.
Crear una base `priority_delivery` y habilitar PostGIS con el rol migrador.
Configurar mediante variables de entorno `ConnectionStrings__Database`, `Bootstrap__Email`, `Bootstrap__Password`.
Ejemplo de conexión sin contraseña: `Host=127.0.0.1;Database=priority_delivery;Username=priority`;
añadir la contraseña local sin publicarla. Ejecutar `./infrastructure/dev-api.ps1 -Initialize`.
En otra terminal ejecutar `pnpm install --frozen-lockfile` y `pnpm dev`.

## Primer flujo interno
1. Crear cliente remitente y repartidor; declarar su disponibilidad y horario.
2. Definir polígonos reales de cobertura (orden de coordenadas: longitud, latitud).
3. Crear solicitud con contenido, dimensiones, valor, ubicaciones y modalidad.
4. Cotizar con distancia/navegación verificadas por operador y hora prevista.
5. Pasar a pendiente; confirmar precio/condiciones, asignación y reserva completa.
6. Registrar estados, incidencias/devolución y movimientos financieros según ocurran.

Las reglas de capacidad, exclusividad y mercancía se validan en servidor. Una solicitud no confirma servicio.
Ver [BUSINESS_RULES](docs/BUSINESS_RULES.md) para supuestos comerciales y límites provisionales.

## Verificación
```powershell
dotnet test PriorityDelivery.slnx -c Release
pnpm --dir apps/admin-web check
```
En este workspace, para usar el SDK local en la terminal:
```powershell
$env:DOTNET_ROOT = "$PWD/.tools/dotnet"
$env:DOTNET_CLI_HOME = "$PWD/.tools/dotnet-home"
$env:NUGET_PACKAGES = "$PWD/.tools/nuget"
$env:PATH = "$env:DOTNET_ROOT;$env:PATH"
```

Para integración real, definir `PRIORITY_TEST_DATABASE` con una conexión a **priority_delivery_test**.
El fixture recrea exclusivamente esa base. Sin variable, las pruebas de integración se omiten explícitamente.
E2E requiere API/panel iniciados y variables `PRIORITY_E2E_EMAIL` / `PRIORITY_E2E_PASSWORD` de desarrollo:
```powershell
pnpm --dir apps/admin-web exec playwright install chromium
pnpm --dir apps/admin-web test:e2e
```
Puede usarse `PLAYWRIGHT_CHROMIUM_EXECUTABLE` si ya existe Chromium instalado.
E2E crea registros solo en desarrollo; nunca apuntar a datos comerciales.

## Documentación
- [Estado verificado y siguiente tarea](docs/IMPLEMENTATION_STATUS.md)
- [Arquitectura, seguridad y respaldos](docs/ARCHITECTURE.md)
- [API y contratos futuros](docs/API_CONTRACTS.md); OpenAPI: `/openapi/v1.json` con rol Admin
- [Plan de pruebas](docs/TEST_PLAN.md)
- [Pendientes legales](docs/LEGAL_PENDING.md)
- [Visión y alcance](docs/PROJECT_MASTER.md)
