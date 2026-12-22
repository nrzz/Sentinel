# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Security

- An incoming `X-Correlation-ID` is accepted only when it is 1 to 64 characters of ASCII letters, digits, `-`, `_`, `.` or `:`; anything else is replaced with a generated id, so a caller can no longer put line breaks or other control characters into log entries (CodeQL `cs/log-forging`)
- `Microsoft.Bcl.Cryptography` is pinned to 10.0.16 (GHSA-jhxf-6qff-p2jg; it comes in through the JWT packages) and the CLI uses `YamlDotNet` 18.1.2 (GHSA-r5w3-c3gf-w53h). The first advisory made `dotnet restore` fail

### Changed

- Go SDK module path is now `github.com/nrzz/Sentinel/sdk/go`, so `go get` resolves from this repository

### Fixed

- A fresh PostgreSQL database can be migrated: the `jsonb` and `text[]` columns of the initial schema had their `{}` default quoted twice and PostgreSQL refused it with 22P02 (#142). Integration tests now run every migration against an empty database
- `GET /users`, `GET /tenants` and `GET /tenants/{id}/members` answer 200 against PostgreSQL instead of 500, and `POST /auth/refresh` and API-key lookup work: Dapper could not build the row types because Npgsql returns `timestamptz` as `DateTime` (and a `text[]` as `Array`) while the types declared `DateTimeOffset` and `string[]` constructor parameters, and the API-key query selected snake_case column names (#143). Integration tests now read every such row type, and call these endpoints, against a real migrated database
- A first install through `docker compose` can start the API: ClickHouse now has a development password (`CLICKHOUSE_PASSWORD`, default `sentinel_dev_password`, in the compose file, `docker/.env.example` and the API and worker development settings). With an empty password the ClickHouse image disabled network access for the `default` user and the API stopped on start with Code 516 (#148)
- SDK, CLI and example defaults point at the API's default port (`http://localhost:5018`) instead of `5000`
- SDK guide installs the SDKs from this repository instead of unpublished registry packages

## [0.7.0] — 2026-07-09

### Added

- API-key authentication for log/metric/trace ingestion (`X-Api-Key` or `Bearer sent_*`)
- RBAC permission policies enforced per API feature group
- Production configuration validation (JWT secrets, CORS, ingestion auth, seeded admin)
- `POST /api/v1/alerts/executions/{id}/silence` and `GET /api/v1/alerts/executions`
- `PATCH /api/v1/plugins/{id}` toggle endpoint
- `PATCH /api/v1/incidents/{id}` partial update endpoint
- CodeQL security scanning workflow
- CI gate for vulnerable NuGet packages (`dotnet list package --vulnerable`)
- Helm chart v0.7.0 and release pipeline

### Changed

- Frontend aligned to backend API contracts (alert rules/executions, plugin status, incident fields)
- API enums serialized as camelCase strings (integers still accepted on input)
- CORS restricted to configured origins in production; permissive only in Development
- Open registration and default admin seeding gated behind `Security` config flags
- Release workflow integration tests are now blocking

### Fixed

- Frontend/backend mismatches for alerts, plugins, and incidents
- `release.yml` masking integration test failures with `continue-on-error`

## [0.1.0] — 2026-03-01

Initial public scaffolding: .NET 10 API, React frontend, Docker Compose stack, JWT auth, and CI pipeline.

[Unreleased]: https://github.com/nrzz/Sentinel/compare/v0.7.0...HEAD
[0.7.0]: https://github.com/nrzz/Sentinel/compare/v0.1.0...v0.7.0
[0.1.0]: https://github.com/nrzz/Sentinel/releases/tag/v0.1.0
