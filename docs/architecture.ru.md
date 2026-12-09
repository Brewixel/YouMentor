# Архитектура

[English version](architecture.md) · [Вернуться к README](../README.ru.md)

Основное приложение YouMentor разделено на четыре проекта, зависимости которых направлены к доменному и application-слоям. Отдельный NotificationService взаимодействует с ним через RabbitMQ.

```text
Api
 └── Application
      ├── Domain
      └── application interfaces
           ▲
           │ реализует
           │
      Infrastructure
           └── PostgreSQL
```

## Проекты

### Domain

Содержит сущность `Session`, статусы сессии, переходы состояний, бизнес-инварианты, доменные типы результатов и текущую модель хранения Outbox.

Доменная модель контролирует правила:

- сессия должна начинаться в будущем;
- забронировать можно только свободную будущую сессию;
- сессию нельзя отменить после начала;
- время нормализуется в UTC.

Проект не зависит от ASP.NET Core и persistence.

### Application

Содержит команды, запросы, MediatR handlers, FluentValidation validators, specifications, mapping и application-интерфейсы.

Endpoints передают сценарии handlers. Handler связывает контекст пользователя, доменные методы, persistence и resilience policies. OutboxService добавляет намерение отправить уведомление в текущий unit of work; сигнал через Channel будит воркер после коммита.

### Infrastructure

Содержит EF Core `DbContext`, конфигурацию PostgreSQL, mappings сущностей, миграции, реализации persistence-интерфейсов и отправитель уведомлений через MassTransit.

PostgreSQL остаётся источником истины. EF Core optimistic concurrency обнаруживает конкурирующие изменения.

### Api

Содержит Minimal API endpoints, dependency injection, JWT-аутентификацию, authorization policies, exception handling, Problem Details, OpenAPI, Scalar и регистрацию Polly pipeline. API также хостит `OutboxWorker`, который захватывает ожидающие записи и отправляет уведомления в восьми параллельных задачах максимум.

### Contracts

Содержит общий контракт сообщения `SendNotification`.

### NotificationService

Отдельный сервис-потребитель RabbitMQ со своей базой PostgreSQL, EF Core context и миграциями. Сохраняет запись Inbox и историю уведомления в одной транзакции, используя `(NotificationId, Source)` для дедупликации.

## Поток команды

1. Аутентифицированный запрос поступает в Minimal API endpoint.
2. Endpoint отправляет команду через MediatR.
3. Валидация выполняется pipeline behavior.
4. Handler загружает актуальное состояние и вызывает доменное поведение.
5. EF Core сохраняет результат в PostgreSQL. При успешном бронировании в той же транзакции создаётся запись Outbox.
6. Ожидаемые ошибки преобразуются в типизированные результаты и HTTP-ответы.

## Границы архитектуры

Четыре проекта основного приложения образуют один развёртываемый API с фоновым OutboxWorker. NotificationService — отдельно развёртываемый сервис со своей БД. Сервисы разделяют контракты сообщений и взаимодействуют через RabbitMQ без прямого доступа к данным друг друга.

OutboxWorker реализует at-least-once delivery: отправку в брокер и обновление статуса Outbox нельзя атомарно закоммитить в двух системах. Transactional Inbox потребителя предотвращает повторное сохранение уведомления с той же идентичностью.
