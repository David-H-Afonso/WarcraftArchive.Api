# WarcraftArchive API

[English](README.md) · [Español](README.es.md) · [Cliente web](https://github.com/David-H-Afonso/WarcraftArchive.Front) · [Actions](https://github.com/David-H-Afonso/WarcraftArchive.Api/actions) · [Versiones](https://github.com/David-H-Afonso/WarcraftArchive.Api/releases)

WarcraftArchive organiza personajes, bandas guerreras y actividades de World of
Warcraft. Su API guarda el progreso y los reinicios semanales por usuario, con
importación y exportación CSV, panel de seguimiento y conexión opcional con
Battle.net y Household. Usa ASP.NET Core, EF Core y SQLite.

## Ejecutar en local

Instala el [SDK de .NET 9](https://dotnet.microsoft.com/download/dotnet/9.0).

```sh
git clone https://github.com/David-H-Afonso/WarcraftArchive.Api.git
cd WarcraftArchive.Api
cp .env.example .env
dotnet restore WarcraftArchive.Api.sln
```

En PowerShell, usa `Copy-Item .env.example .env`. Define `JWT_SECRET_KEY` con una
clave aleatoria y única y ajusta `DATABASE_PATH` a una ruta local con escritura.
Usa `MEDIA_STORAGE_ROOT` para la carpeta de medios y exportaciones. Configura
`CORS_ALLOWED_ORIGINS` para tu frontend. SQLite se migra al arrancar.

```sh
dotnet run --project WarcraftArchive.Api.csproj --launch-profile http
```

El perfil HTTP escucha en **http://localhost:5020**. Consulta `/health` y `/swagger`.
Los datos de cada cuenta están aislados. Para el administrador inicial, usa
`SEED_ADMIN_ENABLED` y los ajustes `SEED_ADMIN_EMAIL`, `SEED_ADMIN_USERNAME` y
`SEED_ADMIN_PASSWORD` en el entorno de la API. Desactiva la creación inicial
cuando exista esa cuenta.

## Household y Battle.net

- Household solicita consentimiento con PKCE S256. `HOUSEHOLD_REDIRECT_URIS`
  enumera las URI exactas. Los permisos `profile.read`, `dashboard.read` y
  `tracking.status.write` se aplican solo al usuario conectado. Si Household
  solicita un permiso persistente, la clave de renovación dura hasta revocarla;
  el acceso sigue siendo temporal y los permisos vencidos requieren otro consentimiento.
- Configura las credenciales de Battle.net en la API, nunca en el navegador.
  Las rutas de prueba de OAuth solo se montan en desarrollo. `.env.example`
  enumera las opciones; el [README en inglés](README.md#battlenet-development-probe)
  incluye la tabla de endpoints y el contrato de sincronización.

## Compilar, probar y publicar

```sh
dotnet build WarcraftArchive.Api.sln --configuration Release
dotnet test WarcraftArchive.Api.sln --configuration Release --no-build
node scripts/versioning/cli.mjs install
```

Las pruebas viven en `tests/WarcraftArchive.Api.Tests`. Node.js 22+ solo es
necesario para [versionar cada commit](scripts/versioning/README.md). Actions valida
el rango, ejecuta las pruebas y publica el HEAD verificado de `master` como
`ghcr.io/david-h-afonso/warcraftarchive-api:<versión>` y una release de GitHub.
En `ci/*` construye la imagen amd64/arm64 sin publicarla. Consulta la
[arquitectura](docs/backend/02-backend-architecture-standard.md) del backend.

El contenedor escucha en **8080**. Conserva `/data` con la base, las claves
persistentes, medios y exportaciones. Haz una copia antes de actualizar. Si la
API falla al arrancar, comprueba la clave de firma y los permisos de escritura;
si solo falla desde el navegador, revisa el origen permitido. Comunica errores en
[GitHub Issues](https://github.com/David-H-Afonso/WarcraftArchive.Api/issues).

## Licencia

MIT.
