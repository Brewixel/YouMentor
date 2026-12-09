# Architecture

[Русская версия](architecture.ru.md) · [Back to README](../README.md)

The main YouMentor application is organized into four projects with dependencies directed toward the domain and application layers. A separate NotificationService communicates with it through RabbitMQ.

```text
Api
 └── Application
      ├── Domain
      └── application interfaces
           ▲
           │ implemented by
           │
      Infrastructure
           └── PostgreSQL
```

## Projects

### Domain

Contains the `Session` entity, session statuses, state transitions, business invariants, domain result types, and the current outbox persistence model.

The domain model controls rules such as:

- a session must start in the future;
- only a free future session can be booked;
- a session cannot be cancelled after it starts;
- timestamps are normalized to UTC.

The domain project does not depend on ASP.NET Core or persistence.

### Application

Contains commands, queries, MediatR handlers, FluentValidation validators, specifications, mapping, and application interfaces.

Endpoints delegate use cases to handlers. Handlers coordinate authorization context, domain methods, persistence, and resilience policies. The outbox service adds notification intents to the current unit of work; a Channel-based signal wakes the dispatcher after commit.

### Infrastructure

Contains the EF Core `DbContext`, PostgreSQL configuration, entity mappings, migrations, persistence implementations, and the MassTransit notification sender.

PostgreSQL is the source of truth. EF Core optimistic concurrency is used to detect competing updates.

### Api

Contains Minimal API endpoints, dependency injection, JWT authentication, authorization policies, exception handling, Problem Details mapping, OpenAPI, Scalar, and Polly pipeline registration. The API also hosts `OutboxWorker`, which claims pending records and sends notifications in up to eight parallel tasks.

### Contracts

Contains the shared `SendNotification` message contract.

### NotificationService

An independently hosted RabbitMQ consumer with its own PostgreSQL database, EF Core context, and migrations. It persists an inbox record and notification history in one transaction, using `(NotificationId, Source)` for deduplication.

## Request flow

A typical command follows this path:

1. An authenticated request reaches a Minimal API endpoint.
2. The endpoint sends a command through MediatR.
3. Validation runs through the pipeline behavior.
4. The handler loads current state and invokes domain behavior.
5. EF Core persists the result to PostgreSQL. Successful bookings also persist an outbox record in the same transaction.
6. Expected failures are converted to typed results and mapped to HTTP responses.

## Architectural boundaries

The four main application projects form one deployable API with a hosted outbox worker. NotificationService is a separate deployable service with its own database. The services share message contracts and communicate through RabbitMQ, without direct access to each other's data.

The outbox worker implements at-least-once delivery: a broker send and an outbox status update cannot be committed atomically across the two systems. The consumer's transactional inbox prevents repeated persistence of the same notification identity.
