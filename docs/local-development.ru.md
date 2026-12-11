# Локальная разработка

[English version](local-development.md) · [Назад в README](../README.ru.md)

## Запуск YouMentor

Запустите Docker и выполните команду из корня репозитория.

```powershell
docker compose up --build --wait --wait-timeout 600
```

Compose запускает PostgreSQL и RabbitMQ, создаёт базы данных и применяет миграции EF Core перед запуском каждого приложения. Keycloak импортирует realm при первом запуске. Импорт 1100 тестовых пользователей может занять несколько минут.

| Сервис | Адрес | Локальный логин и пароль |
|---|---|---|
| Документация API | http://localhost:5000/scalar/v1 | |
| Keycloak | http://localhost:8080 | `admin` / `admin` |
| PostgreSQL | `localhost:5435` | `postgres` / `postgres` |
| RabbitMQ Management | http://localhost:15672 | `youmentor` / `youmentor` |
| RabbitMQ AMQP | `localhost:5672` | `youmentor` / `youmentor` |

У каждой базы свой владелец. По умолчанию локальный пароль совпадает с логином.

| База | Владелец |
|---|---|
| `sessions` | `sessions_owner` |
| `notifications` | `notifications_owner` |
| `keycloak` | `keycloak_owner` |

В DBeaver можно подключаться ко всем трём базам под пользователем `postgres`. Локальные значения можно переопределить через переменные окружения или файл `.env`, исключённый из Git. Задайте пароли до первого запуска. Если роль уже существует, при смене переменной нужно также изменить её пароль в PostgreSQL.

## Тестовые пользователи

В realm `youmentor` настроен клиент `youmentor-api` с ролями клиента `mentor` и `student`. Доступны логины от `mentor1` до `mentor100` и от `student1` до `student1000`. Пароль каждого тестового пользователя совпадает с логином.

Локальный клиент поддерживает direct grant для запросов к API и нагрузочных тестов. Пример запроса к API от имени `student1` приведён в [английской версии руководства](local-development.md#sign-in-as-a-fixture-user). Время жизни локального access token — восемь часов.

Keycloak пропускает импорт существующего realm. Чтобы добавить тестовых пользователей в этот realm и сохранить его данные, используйте Keycloak Admin API или частичный импорт.

## Запуск отдельных сервисов

```powershell
docker compose up -d rabbitmq
docker compose up -d --build --wait notification-service
```

Вторая команда запускает воркер вместе с PostgreSQL, подготовкой баз, миграциями NotificationService и RabbitMQ. Для запуска API на хосте используйте .NET SDK.

```powershell
docker compose up -d --wait keycloak rabbitmq
dotnet run --project Api/Api.csproj -- --migrate
dotnet run --project Api/Api.csproj
```

При запуске на хосте используются настройки из `appsettings.Development.json`. Если вы изменили локальные пароли, передайте соответствующую строку подключения через `ConnectionStrings__DefaultConnection` или конфигурацию .NET.

## Существующие локальные данные

Compose по-прежнему использует том PostgreSQL `pgdata` в проекте по умолчанию. Если база уже существует и принадлежит другому пользователю, подготовка завершится ошибкой. Сохраните резервную копию и передайте владение базой и её объектами соответствующей роли либо восстановите данные в новом Compose-проекте перед запуском миграций. Данные из прежней отдельной базы Keycloak можно перенести через резервную копию или экспорт realm.

## Остановка и тесты

```powershell
docker compose down
dotnet test YouMentor.slnx
```

Первая команда сохраняет том базы. Для интеграционных тестов нужен работающий Docker. Тесты запускают отдельный контейнер PostgreSQL.

Настройки и команды для выпуска описаны в [руководстве по развёртыванию](deployment.md).
