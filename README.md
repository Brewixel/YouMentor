# YouMentor — Reliable Distributed Backend for Mentorship Booking

[Русская версия](README.ru.md)

YouMentor is a distributed .NET backend for creating, booking, and cancelling mentorship sessions.

The project explores practical backend engineering challenges: concurrent data modifications, transactional consistency, reliable asynchronous messaging, fault tolerance, and idempotent message processing.

## Engineering highlights

| Challenge | Solution |
|---|---|
| Competing session bookings | EF Core optimistic concurrency and targeted Polly retries |
| Consistency between business operations and messaging | Transactional Outbox |
| Concurrent background processing | PostgreSQL `FOR UPDATE SKIP LOCKED` and bounded parallelism |
| Temporary broker unavailability | Retry, Circuit Breaker, Timeout, and automatic delivery recovery |
| Duplicate message delivery | Transactional Inbox and database-level deduplication |
| Efficient outbox polling | Composite partial index and Channel-based signaling |
| Verification of persistence and concurrency | PostgreSQL integration tests with Testcontainers |

## Architecture

Two independently deployable services communicate through RabbitMQ:

- **YouMentor API** — manages mentorship sessions, business rules, authorization, and transactional message production.
- **NotificationService** — consumes notification commands, deduplicates messages, and persists notification history in its own PostgreSQL database.

The main application follows Clean Architecture and uses CQRS with MediatR. The services share a message contract, not a domain model or database.

![YouMentor architecture](docs/diagrams/architecture.svg)

[Architecture details](docs/architecture.md)

## Concurrency-safe booking

Multiple students may attempt to book the same available session simultaneously. EF Core optimistic concurrency detects conflicting updates. A targeted Polly pipeline clears stale tracked state on a conflict, reloads the session, and re-evaluates the domain rules.

Only `DbUpdateConcurrencyException` is retried, up to twice with a fixed 25 ms delay. Validation failures, authorization failures, and ordinary business conflicts are not retried.

The same concurrency handling approach is applied to session cancellation.

[Concurrency handling](docs/concurrency.md)

## Reliable asynchronous messaging

A successful booking creates a `SendNotification` command for the mentor. The session update and outbox record are persisted in the same PostgreSQL transaction, without waiting for RabbitMQ.

The custom Transactional Outbox implementation includes:

- Channel-based signaling with fallback polling every 30 seconds.
- Up to eight concurrent message-processing tasks, each with its own DI scope and database transaction.
- Concurrent message claiming using `FOR UPDATE SKIP LOCKED`.
- A composite partial index on pending records, ordered by creation time and ID.
- MassTransit delivery with RabbitMQ publisher confirmations and the mandatory flag, before marking a message as sent.
- Failure handling for incompatible notification payloads.

Pending messages remain in PostgreSQL if delivery fails. The delivery model is at-least-once: a successful broker send followed by a database failure can lead to another delivery of the same notification.

## Fault tolerance

The outbox delivery pipeline uses Polly in the following order:

![Outbox delivery: Retry → Circuit Breaker → Timeout → RabbitMQ Send](docs/diagrams/outbox-pipeline.svg)

The configuration is designed for an assumed workload of approximately **100 messages per minute**, including extended idle periods and temporary broker outages. This is a design target for the initial configuration, not a measured capacity limit or SLA.

| Setting | Value | Purpose |
|---|---:|---|
| Timeout per attempt | 5 s | Bound an individual send attempt |
| Maximum retries | 2 | Retry temporary send timeouts |
| Initial retry delay | 500 ms | Exponential backoff with jitter |
| Minimum throughput | 2 attempts | Detect failures even during low traffic |
| Failure ratio | 80% | Avoid opening the circuit after one failure and one success |
| Sampling duration | 20 s | Evaluate recent send attempts |
| Break duration | 30 s | Give the broker time to recover |

The circuit breaker observes individual send attempts, including retries. After an idle period, even one pending notification can contribute enough failed attempts to open the circuit. Retry handles send timeouts, but does not retry calls rejected by an open circuit.

On a dependency failure, the worker stops scheduling new tasks, waits for in-flight tasks, and applies a cooldown using the circuit breaker's retry interval when available, or a five-second fallback. Pending messages are processed automatically after recovery.

## Idempotent notification processing

NotificationService implements a Transactional Inbox. A notification has a stable composite key:

```text
(NotificationId, Source)
```

The inbox record and notification history are persisted within the same database transaction. The composite primary key prevents duplicate processing, including concurrent deliveries and messages with different MassTransit message IDs.

The current implementation records in-app notification history; external notification delivery and cancellation notifications are not implemented yet. Consumer-side retry and automatic recovery from its own database outages are planned separately.

## Authentication and authorization

The API validates JWT access tokens issued by Keycloak. Mentors can create and cancel their own sessions, students can book free future sessions, and all session endpoints require authentication.

[Authentication and authorization](docs/authentication.md)

## Testing

The project uses xUnit, FluentAssertions, Moq, and Testcontainers. Integration tests apply actual EF Core migrations to PostgreSQL containers and verify:

- Session state transitions, competing bookings, and retry exhaustion.
- Transactional consistency between bookings and outbox records.
- Concurrent outbox processing and bounded parallelism.
- Recovery after simulated sender failures and incompatible payload handling.
- Concurrent notification deduplication and atomic inbox/history persistence.

Outbox tests use a controlled notification sender, and consumer tests exercise persistence against real PostgreSQL; they do not replace end-to-end broker failure tests.

GitHub Actions restores, builds, and tests pull requests targeting `dev`.

[Testing strategy](docs/testing.md)

## Tech stack

| Area | Technologies |
|---|---|
| Backend | .NET 10, ASP.NET Core Minimal APIs |
| Architecture | Clean Architecture, CQRS, MediatR, FluentValidation |
| Persistence | PostgreSQL 18, Entity Framework Core |
| Messaging | RabbitMQ, MassTransit |
| Resilience | Polly |
| Authentication | Keycloak, JWT, role-based authorization |
| Testing | xUnit, FluentAssertions, Moq, Testcontainers |
| Infrastructure | Docker Compose, GitHub Actions |

## Local development

See the [local development guide](docs/local-development.md) for infrastructure setup, Keycloak configuration, database migrations, API startup, and test commands.

## Next steps

- Observability with OpenTelemetry, Prometheus, and Grafana.
- Load and broker outage testing with k6.
- Consumer resilience and failed-message recovery.
- Redis caching and cache resilience.
