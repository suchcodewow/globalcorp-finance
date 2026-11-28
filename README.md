# globalcorp-finance

Banking service for the Globalcorp demo estate: accounts, transactions and transfers.
The `globalcorp-heritage` UI calls it when `FINANCE_MODE=http`.

- **Stack:** C# / .NET 10 (LTS), ASP.NET Core minimal API, Dapper + MySqlConnector
- **Storage:** in-memory (default) or **MySQL 8.4 LTS**, chosen with `STORAGE_MODE`
- **Schema:** a Liquibase changelog in [`db/changelog`](db/changelog), applied by Harness Database DevOps
- **Tests:** NUnit. Unit tests for Harness Test Intelligence, plus MySQL integration tests (Testcontainers)
- **Image:** chiseled ASP.NET runtime: no shell, non-root, ~190 MB; uses ~60 MiB of memory at runtime

## Quick start

```bash
dotnet run --project src/Finance.Api            # in-memory, http://localhost:8081
dotnet test tests/Finance.Tests                 # unit + API tests (no Docker needed)
dotnet test tests/Finance.IntegrationTests      # real MySQL 8.4 via Docker
docker compose up --build                       # MySQL + Liquibase + API in db mode on :8081
```

Then try `curl localhost:8081/api/v1/users/jdoe/accounts`.

## API

Implements the finance section of the shared
[API contract](https://github.com/suchcodewow/globalcorp-heritage/blob/main/docs/api-contracts.md):

| Method | Path |
|---|---|
| GET | `/api/v1/users/{username}/accounts` |
| GET | `/api/v1/users/{username}/transactions?limit=25&accountId=` |
| POST | `/api/v1/users/{username}/transfers` |
| GET | `/health/live`, `/health/ready` |

Any unknown username is created on first request, with accounts and 60 days of history
generated from a seed derived from the username. The same username always produces the
same starting data in both storage modes.

## Configuration

| Env var | Default | Purpose |
|---|---|---|
| `STORAGE_MODE` | `memory` | `memory` or `db` |
| `FINANCE_DB_CONNECTION` | | Full MySQL connection string (overrides the parts below) |
| `MYSQL_HOST` / `MYSQL_PORT` | `localhost` / `3306` | |
| `MYSQL_DATABASE` / `MYSQL_USER` | `finance` / `finance` | |
| `MYSQL_PASSWORD` | | Use a Kubernetes secret (see `chart/finance/values.yaml`) |

In `db` mode, `/health/ready` stays unhealthy until MySQL is reachable **and** the changelog
has been applied. The service never creates or alters tables itself.

## Schema changes

1. Add a new file under `db/changelog/changes/` (Liquibase formatted SQL, with a `--rollback`).
2. Include it at the end of `db/changelog/changelog.yaml`.
3. Never edit a changeset that has already been applied.

The integration tests run every changeset against a real MySQL. Locally,
`docker compose up` applies the changelog with the same Liquibase that Harness uses.

## Layout

```
src/Finance.Api/
  Domain/     models, seed derivation, customer generator, business rules
  Storage/    IFinanceRepository + InMemory and MySql implementations
  Api/        HTTP endpoints
  Program.cs  wiring, storage switch, health checks
db/changelog/ Liquibase changelog (MySQL)
tests/Finance.Tests/              unit + in-memory API tests (Test Intelligence)
tests/Finance.IntegrationTests/   MySQL tests via Testcontainers
chart/finance/  Helm chart
.harness/       Harness pipeline YAML
```
