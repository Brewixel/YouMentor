# Repository Guidelines

## Project Overview

YouMentor is a .NET 10 backend organized around Clean Architecture
and CQRS. The solution file is `YouMentor.slnx`.

See `README.md` for the project overview, architecture, technology stack,
and environment setup.

## Architecture

- Preserve existing architectural boundaries and dependency directions.
- Keep business invariants in Domain and use-case orchestration in Application.
- Keep persistence, messaging, and external integrations in Infrastructure.
- Keep NotificationService independent of the main application's
  persistence and domain model.
- Preserve transactional consistency and idempotency guarantees when
  modifying Outbox, Inbox, or message processing.
- Prefer simple solutions consistent with existing patterns.
  Avoid unnecessary abstractions and unrelated refactoring.

## Coding Conventions

- Follow `.editorconfig` and existing code conventions.
- Use nullable reference types, file-scoped namespaces, and standard
  C# naming conventions.
- Prefer one top-level type per file.
- Keep related CQRS commands, queries, and handlers together
  following the existing feature-based organization.
- Use the `Async` suffix for asynchronous methods where appropriate.
- Pass cancellation tokens through asynchronous I/O operations.
- Use structured logging with named message template parameters.
- Use `TimeProvider` for application-controlled timestamps.

## Development Workflow

- Limit changes to the requested scope.
- Preserve unrelated changes in the working tree.
- Do not modify generated `bin/` or `obj/` files.
- Run builds and tests only when explicitly requested.
- Do not apply migrations or modify persistent infrastructure
  without explicit authorization.
- Do not commit, push, or merge changes unless requested.
- Report completed verification and any checks that were not performed.

## Build and Development Commands

Run commands from the repository root.

| Command | Purpose |
|---|---|
| `dotnet restore YouMentor.slnx` | Restore dependencies |
| `dotnet build YouMentor.slnx` | Build the solution |
| `dotnet test YouMentor.slnx` | Run all tests |
| `dotnet run --project Api/Api.csproj` | Run the main API locally |
| `docker compose up -d --build` | Build and start the local environment |
| `docker compose config` | Validate Compose configuration |

Apply EF Core migrations using the corresponding project's DbContext
and migration configuration. The main application and NotificationService
own separate databases.

## Testing Guidelines

- Use xUnit, FluentAssertions, Moq, and Testcontainers.
- Reuse existing test fixtures and helpers.
- Prefer unit tests for business logic and integration tests for
  persistence, transactions, concurrency, and messaging behavior.
- Use real PostgreSQL for tests that depend on database-specific behavior.
- Verify observable behavior rather than implementation details.
- Avoid arbitrary delays and unnecessary test infrastructure.
- Cover important failure scenarios without pursuing coverage for its own sake.

Integration tests require Docker.

## Security and Configuration

- Never commit credentials, tokens, or other secrets.
- Use environment variables, user secrets, or local configuration.
- Verify target databases before applying migrations.
- Do not delete existing databases, Docker volumes, or persistent
  data without explicit authorization.

## Commits and Pull Requests

Use Conventional Commits with a capitalized subject.

Examples:

- `feat: Add transactional outbox`
- `fix: Handle duplicate notifications`
- `test: Cover concurrent message processing`

PR titles targeting `dev` must use one of:
`feat`, `fix`, `test`, `refactor`, `ci`, `docs`, `chore`, or `wip`.

Pull requests should describe the changes and their verification.
All required CI checks must pass before merging.
