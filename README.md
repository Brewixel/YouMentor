# YouMentor — Reliable Distributed Backend for Mentorship Booking

[Русская версия](README.ru.md)

## Table of contents

- [Deployment and API testing](#deployment-and-api-testing)
  - [Start the local stack](#start-the-local-stack)
  - [Try the API in Scalar](#try-the-api-in-scalar)
  - [Run the API workflow in Postman](#run-the-api-workflow-in-postman)
- [Tech stack](#tech-stack)
- [Project overview](#project-overview)
- [Engineering highlights](#engineering-highlights)
- [Architecture](#architecture)
- [Concurrency-safe booking](#concurrency-safe-booking)
- [Reliable asynchronous messaging](#reliable-asynchronous-messaging)
- [Fault tolerance](#fault-tolerance)
- [Idempotent notification processing](#idempotent-notification-processing)
- [Authentication and authorization](#authentication-and-authorization)
- [Testing](#testing)
- [Next steps](#next-steps)

## Deployment and API testing

### Start the local stack

With Docker running, run this from the repository root.

~~~powershell
docker compose up --build --wait --wait-timeout 600
~~~

The first start applies both applications' migrations and imports the Keycloak fixture users. For environment settings or host-based development, see the [local development guide](docs/local-development.md). For release images and an HTTPS deployment, see the [production deployment guide](docs/deployment.md).

### Try the API in Scalar

1. Open the [YouMentor API reference](http://localhost:5000/scalar/v1). The **Sessions** section shows each operation's role requirements, request body, and response codes.
2. Under **Authentication**, choose **Keycloak** and click **Authorize**. Sign in as `mentor1` with password `mentor1`. Open **Create a session**, choose **Test Request**, and send the example. Copy the UUID returned in the response.
3. Open the reference in a private browser window and sign in as `student1` with password `student1`. Send **Book a session** with that UUID, then return to the mentor's window to cancel it. If you already have an access token, choose **Bearer** and paste it into the authentication panel.

An existing Keycloak realm keeps its client settings on restart. If you started the stack before browser sign-in was added, add `http://localhost:5000` to **Web origins** for the `youmentor-api` client.

### Run the API workflow in Postman

1. Import [YouMentor.postman_collection.json](postman/YouMentor.postman_collection.json) into Postman Desktop.
2. Open **Booking smoke test** and run the folder in order. The collection uses the default local URLs and accounts, signs in as a mentor and student, creates a future session, checks the mentor schedule and student availability, then books and cancels it.
3. Check the Runner results. Each request asserts its expected HTTP status. To send one request manually, first run the corresponding sign-in and any request that supplies its session or mentor ID.

For custom ports, edit `api_base_url` and `keycloak_base_url` in the collection's **Variables** tab.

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

## Project overview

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

## Next steps

- Observability with OpenTelemetry, Prometheus, and Grafana.
- Load and broker outage testing with k6.
- Consumer resilience and failed-message recovery.
- Redis caching and cache resilience.
