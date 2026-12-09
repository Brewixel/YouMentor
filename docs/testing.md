# Testing strategy

[Русская версия](testing.ru.md) · [Back to README](../README.md)

YouMentor uses domain, application, and integration tests to verify business behavior and persistence.

## Domain tests

Domain tests exercise the `Session` entity without ASP.NET Core or a database.

They cover:

- valid and invalid session creation;
- booking state transitions;
- cancellation state transitions;
- invalid identifiers and duration;
- restrictions based on the current time;
- UTC normalization.

## Application tests

Application tests verify handler behavior around current-user context, expected result types, domain rules, and persistence orchestration.

Fake implementations make authenticated and unauthenticated scenarios explicit.

## PostgreSQL integration tests

Integration tests use Testcontainers to start a real PostgreSQL container.

The test setup:

1. starts an isolated PostgreSQL instance;
2. builds the corresponding EF Core context with Npgsql (snake_case naming in the main application);
3. applies the actual migrations for the application or NotificationService;
4. executes the use case;
5. reads the persisted state through a separate context.

This catches provider-specific behavior that an in-memory database would not reproduce.

## Deterministic time

Production code depends on `TimeProvider` rather than calling the system clock directly.

Tests inject `FakeTimeProvider`, allowing scenarios around future and already-started sessions to use fixed timestamps without delays or flaky timing assumptions.

## Concurrency tests

The suite verifies competing bookings, concurrency conflicts with cancellation, Polly retry execution and exhaustion, and the transactional consistency of booking and outbox records.

## Messaging tests

- OutboxWorker integration tests cover successful processing, retry and recovery through a controlled notification sender, stable notification identity, incompatible payloads, concurrent claims, and the eight-task concurrency limit.
- NotificationService integration tests cover inbox/history persistence, duplicate messages with different transport IDs, concurrent duplicate delivery, independently processed sources, and transaction rollback when history persistence fails.

These tests use real PostgreSQL, but simulate the sending dependency and invoke the consumer with a test message context. Live RabbitMQ outage and load testing are separate follow-up work.

## Continuous integration

Pull requests targeting `dev` run GitHub Actions that restore dependencies, build the solution, and execute the test suite.

Run all tests locally with:

```bash
dotnet test YouMentor.slnx
```

Docker must be available because integration tests create a PostgreSQL container.
