# Harness setup

This repo is host-neutral (no GitHub Actions). Harness can read it through a GitHub connector,
or it can be imported or mirrored into Harness Code.

## Build and deploy pipeline

`.harness/pipelines/finance.yaml` is a v1 (Harness 3.0) pipeline, `globalcorp-finance`, with two stages:

| Stage | Runs on | What it does |
|---|---|---|
| Build | Harness Cloud | Secret scan (Gitleaks) and code scan (Semgrep); Test Intelligence (NUnit unit tests) and MySQL integration tests (Testcontainers); builds and pushes the image to registry `<project>-globalcorp`; scans it (Trivy, criticals with a fix fail the build); adds SLSA provenance, a keyless Cosign signature and an attested SBOM; packages `chart/finance` with that image written into `values.yaml` (`image.ref`) and pushes it to `<project>-globalcorp-charts` as version `1.0.<run number>` |
| Deploy | a pod in the delegate's namespace | Verifies the image signature and waits for a manual approval, then a rolling deploy of the org service `finance` to environment `Dev`, infrastructure `Globalcorp cluster`, namespace `<project>-finance`, and a smoke test from inside the cluster. Rolls back on failure |

`<project>` is the project identifier in lower case with `_` turned into `-`, so the attendee project
`jauntybadger` builds into `jauntybadger-globalcorp` and deploys into `jauntybadger-finance`. The pipeline
has no hard-coded org or project, so the same file works in every workshop project.

It relies on org-level pieces (cluster connector, chart connector, environment, infrastructure, service)
and on the project's two registries, which `globalcorp-platform/scripts/harness-bootstrap.sh` creates.
`globalcorp-platform/docs/harness.md` lists them all.

Other Harness files: `.ticonfig.yaml` (paths Test Intelligence ignores) and the `Dockerfile`.

Add Push and Pull Request webhook triggers. Test Intelligence needs the PR opened and PR merged events.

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
- The service's readiness probe fails until the changelog is applied, so the Deploy stage waits for it.

Setup:
1. Database schema: point it at this repo and `db/changelog/changelog.yaml`.
2. Database instance: a JDBC connector with URL `jdbc:mysql://<host>:3306/finance` and the
   `finance` user. Inside the cluster that's `jdbc:mysql://globalcorp-mysql:3306/finance`.
3. In the deploy pipeline, apply the schema before rolling out the finance service.

MySQL also has Percona toolkit support in Harness DB DevOps, for online schema changes on large
tables, which would make a follow-on demo once `transactions` has grown.

## Deploy

The chart the Deploy stage installs already names the exact image, so the stage takes no values from
the pipeline. Plain `helm install` still works: `image.ref` is empty by default and the chart falls back
to `image.repository:image.tag`.

The pipeline deploys in-memory storage. `storage.mode=db` needs MySQL and the password secret
(`globalcorp-finance-db`, key `password`) in the `<project>-finance` namespace, which the pipeline doesn't
create yet.
