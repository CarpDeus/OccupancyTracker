# V3 configuration

The active V3 UI uses Radzen Blazor for its components, forms, and theme.
The excluded monolithic admin pages have been removed; organization and facility
management use the V3 `/orgs` pages and API clients instead.

Organization admins can create nested location groups in the **Location Groups**
tab and assign or move locations between them. A location without a group belongs
directly to the organization. Groups are organizational only; they do not grant
or change access. The migrator must run before deploying the updated API or UI.

`OccupancyTrackerV3.sln` supports SQL Server, MariaDB 10.11+, and PostgreSQL 14+.
Configure the **migrator**, **API**, and **worker** hosts; the UI and service interfaces do not change.
Services continue using `IRepositorySessionFactory`, `IRepositorySession`, and
`ICrudRepository<T>`. The repository registration selects an EF Core provider
and its context, migrations, and connection string.

## Selecting a datastore

Use the standard ASP.NET Core configuration sources: `appsettings.json`,
environment-specific files, user secrets, environment variables, or command-line
arguments. Environment variables override JSON values; command-line arguments
override both. Store credentials in a secret manager, not tracked files.

| `Datastore` value (case-insensitive) | Connection string configuration key | Environment variable |
| --- | --- | --- |
| `SqlServer` (default) | `ConnectionStrings:SqlServer` | `ConnectionStrings__SqlServer` |
| `MariaDB` | `ConnectionStrings:MariaDB` | `ConnectionStrings__MariaDB` |
| `PostgreSQL` | `ConnectionStrings:PostgreSQL` | `ConnectionStrings__PostgreSQL` |

For example, set `Datastore=PostgreSQL` and
`ConnectionStrings__PostgreSQL='Host=<host>;Database=<database>;Username=<user>;Password=<secret>;SSL Mode=VerifyFull'`.
MariaDB uses
`Server=<host>;Database=<database>;User=<user>;Password=<secret>;SslMode=VerifyFull`.
SQL Server uses
`Server=<host>;Database=<database>;User Id=<user>;Password=<secret>;Encrypt=True;TrustServerCertificate=False`.

Configure the same selected datastore and database in the migrator, API,
and worker. Credentials may differ. Only the selected datastore's connection string is required. Existing SQL Server
deployments may continue using `ConnectionStrings:Occupancy` without setting
`Datastore`. `ConnectionStrings:SqlServer`, when present, takes precedence over
that legacy key. Unknown datastore values and missing or blank selected
connection strings fail startup rather than silently selecting another database.

The existing OIDC, JWT, Sqids, Memcached, email, and Data Protection settings still
apply; see [the configuration reference](../APPSETTINGS.md).

## Email delivery

The worker processes the existing email queue using `Email:Provider`, selected
case-insensitively. If omitted, it uses SendGrid with the existing `SendGridKey`.
Only the selected provider's settings are required. Invalid provider settings
fail when the email processor starts. Set secrets using a secret manager or
environment variables, not tracked configuration files.

| Provider | Required settings | Optional settings |
| --- | --- | --- |
| `SendGrid` | `SendGridKey` | |
| `MailGun` | `Email:MailGun:Domain`, `Email:MailGun:ApiKey` | `Email:MailGun:Region`: `US` (default) or `EU` |
| `SMTP` | `Email:Smtp:Host` | `Email:Smtp:Port` (default `587`), `Email:Smtp:EnableSsl` (default `true`), `Email:Smtp:Username`, `Email:Smtp:Password` |

Set `Email:FromAddress` and `Email:FromName` in the API to the verified sender supported by
the chosen provider. They default to the existing sender address and name for
compatibility. These values are captured when an invitation is queued; changing
them does not alter messages already in the queue. `OccupancyDomain` still
controls invitation links.

SMTP uses STARTTLS when `EnableSsl` is true; implicit TLS (typically port 465)
is not supported. Set it to false only for a trusted server/network, since
messages and credentials will otherwise travel unencrypted. Configure both
username and password for authenticated SMTP, or neither for an anonymous relay.
For example, environment variables use `Email__Provider=SMTP`,
`Email__Smtp__Host=<host>`, `Email__Smtp__Username=<user>`, and
`Email__Smtp__Password=<secret>`. MailGun uses `Email__Provider=MailGun`,
`Email__MailGun__Domain=<sending-domain>`, and `Email__MailGun__ApiKey=<secret>`.

Provider HTTP rejections are recorded as failed in email history and the queue
continues, as with the existing SendGrid processor. SMTP and network transport
exceptions are logged and retried on the next processing interval without
advancing the queue; an ambiguous failure may result in a duplicate delivery.
Run exactly one worker instance: neither processor coordinates across replicas,
so multiple workers can duplicate email delivery and log summaries.

## Containers

The root `Dockerfile.v3` builds the V3 API, worker, and UI independently. Run from the
repository root, not the `V3` directory:

```sh
RELEASE=your-release-or-commit
docker build -f Dockerfile.v3 --target migrator -t "occupancy-migrator:v3-$RELEASE" .
docker build -f Dockerfile.v3 --target api -t "occupancy-api:v3-$RELEASE" .
docker build -f Dockerfile.v3 --target worker -t "occupancy-worker:v3-$RELEASE" .
docker build -f Dockerfile.v3 --target ui -t "occupancy-ui:v3-$RELEASE" .
```

All images use .NET 10 and run as the non-root `app` user. The API and UI listen
on port 8080 and include health checks and the same persistent Data Protection
key path as V2. The worker and migrator expose no HTTP port and do not need key storage.
Use .NET runtime 10.0.16 or later to address CVE-2026-128145. Rebuild container
images with `docker build --pull` and redeploy them so the runtime base image is
updated; updating the NuGet package alone does not update deployed runtimes.
The root `Dockerfile` and default Compose configuration remain V2; see
[the Docker reference](../APPSETTINGS.md#docker) to build both versions.

The standalone `V3/compose.yaml` pulls the `latest` API, UI, worker, and
migrator images from `carpdeus/occupancy-tracker-v3-{service}`. It assumes
those images have been published and are accessible. From the repository root,
copy the shared example and replace its placeholders:

```sh
cp V3/.env.v3.example V3/.env.v3
```

Set `Datastore` and the selected connection string variable from the table
above. For example, for PostgreSQL, replace the SQL Server settings with:

```dotenv
Datastore=PostgreSQL
ConnectionStrings__PostgreSQL='Host=<database-host>;Database=<database>;Username=<user>;Password=<secret>;SSL Mode=VerifyFull'
```

Configure the selected email provider and credentials, sender identity, and
invitation domain. The database must be reachable from the migrator, API, and
worker, and the OIDC provider from the API. Compose supplies Memcached, not a
database. The default SQL Server setup can continue using
`ConnectionStrings__Occupancy` without setting `Datastore`.

```sh
docker compose -f V3/compose.yaml pull
docker compose -f V3/compose.yaml up -d
docker compose -f V3/compose.yaml ps
docker compose -f V3/compose.yaml logs migrator api worker ui
```

The UI is at `http://localhost:5195` and the API at `http://localhost:5236`.
These host ports conflict with the default V2 Compose setup. Keep the existing
HTTPS/proxy, secret-management, and persistent key-volume requirements in the
[Docker reference](../APPSETTINGS.md#docker). After changing the env file,
run `docker compose -f V3/compose.yaml up -d` to recreate affected containers.

**Shared-secret warning:** The shared env file exposes every setting and secret
to all four application containers, including the UI. For least privilege, use
separate service env files or a deployment secret manager. To use separate
files, replace each active `env_file` line in `V3/compose.yaml` with its
commented alternative and create those files in `V3/`. The example labels each
section with the files that need it; copy shared sections into every listed
file. The migrator may use database credentials with different permissions, but
all three database-using services must select the same datastore and database.
Keep all actual env files untracked.

The API and worker wait for successful migrator completion in Compose. Other
deployments must start them only after migrations and seeding have completed.
Neither initializes the database. The old `DatabaseInitialization:Enabled` and `BackgroundProcessors:Enabled`
API settings have no effect in V3; deploy a worker to process queued emails and
occupancy logs. When upgrading, stop processors in old API replicas before
starting the worker to avoid overlap. Monitor the worker process and logs, and
restart it on failure.

## Schema initialization and migration tooling

The one-shot migrator applies migrations and seeding through `IDatabaseMigrator`;
the API no longer does so. For image tagging, configuration alignment,
permissions, failure recovery, and deployment coordination, see the
[Docker reference](../APPSETTINGS.md#docker).
For local development, set `Datastore` and the selected connection string for
the migrator, then run `dotnet run --project V3/OccupancyTracker.Migrator`
from the repository root before starting the API and worker.

SQL Server keeps the original `OccupancyContext` migrations and history.
MariaDB and PostgreSQL have independent initial migrations and snapshots under
`OccupancyTracker.Backend/Models/Migrations/MariaDb` and `PostgreSql`, associated
with `MariaDbOccupancyContext` and `PostgreSqlOccupancyContext`. Start these
providers on new databases. Changing `Datastore` selects another database; it
does **not** move existing records or translate a SQL Server schema.

V3 targets .NET 10 and uses EF Core 9.0.23, Pomelo 9.0.0 with the patched
MySqlConnector 2.6.2 driver, and Npgsql's EF provider 9.0.4.
EF Core packages are aligned to 9 because the MariaDB-compatible Pomelo
provider does not support EF Core 10. Use `dotnet-ef` 9.0.23 for migrations.
MariaDB SQL generation targets 10.11 and PostgreSQL targets 14; generating
migrations does not connect to a server to detect its version.

From the repository root, set the relevant connection string environment
variable, then run, for example:

```sh
dotnet ef migrations add <MigrationName> \
  --project V3/OccupancyTracker.Backend \
  --context MariaDbOccupancyContext \
  --output-dir Models/Migrations/MariaDb
dotnet ef database update \
  --project V3/OccupancyTracker.Backend \
  --context MariaDbOccupancyContext
```

For PostgreSQL use `PostgreSqlOccupancyContext` and
`Models/Migrations/PostgreSql`. For SQL Server use `OccupancyContext` and
`Models/Migrations`. Model changes shared by all providers need a migration for
each context. The design-time factories read environment variables and arguments
after `--`; they do not require API authentication configuration or read its
JSON/user secrets.

SQIDs, invitation codes, and exchange-code hashes use case-sensitive collations
for each provider. PostgreSQL audit dates use `timestamp without time zone` to
preserve the existing services' wall-clock date behavior, including mixed
local/UTC inputs. SSO exchange expiry remains a UTC instant
(`timestamp with time zone`). No service-level date behavior is changed.

## Validation

Run the normal V3 suite with:

```sh
dotnet test V3/OccupancyTrackerV3.sln
```

Live datastore tests are explicit and excluded from normal runs. Provision
disposable databases and set `OccupancyTests__SqlServer`,
`OccupancyTests__MariaDB`, and `OccupancyTests__PostgreSQL` to their connection
strings, then run:

```sh
dotnet test V3/OccupancyTracker.Tests \
  --filter 'FullyQualifiedName~DatastoreIntegrationTests'
```

The tests apply migrations, seed twice, and exercise committed writes,
rollback, generated IDs, case-sensitive lookups, dates, and bulk deletion
through the generic repositories. They remove their inserted business records;
schema, migration history, and seed records remain in the disposable databases.
