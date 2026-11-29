# Harness setup

This repo is host-neutral (no GitHub Actions). Harness can read it through a GitHub connector,
or it can be imported or mirrored into Harness Code.

## CI

| File | Purpose |
|---|---|
| `.harness/pipelines/finance-ci.yaml` | Test Intelligence (unit tests), MySQL integration tests, then build and push |
| `.ticonfig.yaml` | Paths Test Intelligence ignores |
| `Dockerfile` | Self-contained multi-stage build |

1. The pipeline lives in Harness at org `globalcorp`, project `default` (account HarnessEvents). Code lives in the project's
   **Harness Code** repo `globalcorp-finance` (the codebase has no connector), images are pushed
   to the project's **Artifact Registry** `globalcorp-images`, and build images are pulled through
   `org.dockerhub` (anonymous).
2. Import the pipeline from the Harness Code repo (`.harness/pipelines/`). For another project, change
   the org and project at the top of the YAML.
3. Add Push and Pull Request webhook triggers. TI needs the PR opened and PR merged events.

Notes:
- The Test step runs only `tests/Finance.Tests`, which needs no Docker, so TI selection is clean.
  Tests are split by area (`Seeds`, `CustomerGenerator`, `FinanceService`, `InMemoryRepository`,
  `Api`, `StorageSettings`).
- JUnit XML comes from `JunitXml.TestLogger` and lands in `**/results/*.xml`.
- The integration-test step needs a Docker daemon (Harness Cloud Linux VMs provide one). On a
  Kubernetes build farm, either add a Docker-in-Docker background step or drop that step.

## Database DevOps (MySQL)

The schema is owned by Liquibase, not the application:

- Changelog: `db/changelog/changelog.yaml` (includes `changes/*.sql`)
- Every changeset has a `--rollback`, so Harness can roll back schema changes.
- The service's readiness probe fails until the changelog is applied, so CD naturally waits.

Setup:
1. **Database schema:** point it at this repo and `db/changelog/changelog.yaml`.
2. **Database instance:** a JDBC connector with URL `jdbc:mysql://<host>:3306/finance` and the
   `finance` user. Inside the cluster that's `jdbc:mysql://globalcorp-mysql:3306/finance`.
3. In the deploy pipeline, apply the schema **before** rolling out the finance service.

MySQL also has Percona toolkit support in Harness DB DevOps, for online schema changes on large
tables. That's a good follow-on demo once `transactions` has grown.

## CD

Use `chart/finance` as a Helm service. Override `image.repository` and `image.tag` from the
artifact, and set `storage.mode=db` with the MySQL password in a secret
(`globalcorp-finance-db`, key `password`) to run against MySQL.
