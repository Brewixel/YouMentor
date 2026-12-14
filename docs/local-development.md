# Local development

[Русская версия](local-development.ru.md) · [Back to README](../README.md)

## Start YouMentor

With Docker running, run this from the repository root.

```powershell
docker compose up --build --wait --wait-timeout 600
```

Compose starts PostgreSQL and RabbitMQ, creates the databases, and applies each application's EF Core migrations before starting it. Keycloak imports the development realm on its first start. Importing 1,100 fixture accounts can take a few minutes.

| Service | Address | Local login |
|---|---|---|
| API documentation | http://localhost:5000/scalar/v1 | |
| Keycloak | http://localhost:8080 | `admin` / `admin` |
| PostgreSQL | `localhost:5435` | `postgres` / `postgres` |
| RabbitMQ management | http://localhost:15672 | `youmentor` / `youmentor` |
| RabbitMQ AMQP | `localhost:5672` | `youmentor` / `youmentor` |

Each database has its own owner login. The default local password matches the login.

| Database | Owner |
|---|---|
| `sessions` | `sessions_owner` |
| `notifications` | `notifications_owner` |
| `keycloak` | `keycloak_owner` |

In DBeaver, use the `postgres` login to connect to any of the three databases. Local defaults can be overridden with environment variables or an ignored `.env` file. Set database passwords before the first bootstrap. Changing a Compose variable later also requires changing the corresponding existing PostgreSQL role.

## Sign in as a fixture user

The `youmentor` realm contains client `youmentor-api` and client roles `mentor` and `student`. The fixture logins are `mentor1` through `mentor100` and `student1` through `student1000`. Each fixture's password is its username.

The local client supports direct grants for API and load-test use. This PowerShell example calls the sessions endpoint as `student1` using an eight-hour development access token.

```powershell
$token = Invoke-RestMethod -Method Post -Uri 'http://localhost:8080/realms/youmentor/protocol/openid-connect/token' -Body @{
    grant_type = 'password'
    client_id = 'youmentor-api'
    username = 'student1'
    password = 'student1'
}

$from = [DateTime]::UtcNow
$to = $from.AddDays(7)
Invoke-RestMethod "http://localhost:5000/api/sessions/free?from=$($from.ToString('O'))&to=$($to.ToString('O'))" -Headers @{
    Authorization = "Bearer $($token.access_token)"
}
```

Startup import skips a realm that already exists. To add fixtures to an existing realm while keeping its users, use a Keycloak Admin API job or a partial import. A fresh local project imports the repository configuration on first start.

## Start individual services

```powershell
docker compose up -d rabbitmq
docker compose up -d --build --wait notification-service
```

The second command brings up PostgreSQL, database setup, the notification migration job, and RabbitMQ with the worker. To run the API on the host with the .NET SDK, start its dependencies and apply its migrations with the application's migration mode.

```powershell
docker compose up -d --wait keycloak rabbitmq
dotnet run --project Api/Api.csproj -- --migrate
dotnet run --project Api/Api.csproj
```

The host application uses the connection settings in `appsettings.Development.json`. If you customize the local database passwords, provide the matching host-side connection string through `ConnectionStrings__DefaultConnection` or .NET configuration.

## Existing local data

The default project continues to use its PostgreSQL `pgdata` volume. Bootstrap stops if an existing application database belongs to a different login. To keep that data, back it up and either transfer ownership of the database and its application objects to the corresponding owner login, or restore it into a fresh Compose project before starting the migration jobs. The old dedicated Keycloak database is a separate source. Export the realm from the old instance or back up its database if you want to carry that state forward.

## Stop or test

```powershell
docker compose down
dotnet test YouMentor.slnx
```

The first command preserves the database volume. Integration tests use Docker and start their own isolated PostgreSQL container.

For deployment with release images and a production realm, see [Production deployment](deployment.md).
