# Production deployment

Use the shared Compose file with the explicit production override on a dedicated Docker host or under a separate Compose project name. Provide a host HTTPS reverse proxy for the API and Keycloak. The production Compose layer binds their upstream ports to the host loopback interface. PostgreSQL and RabbitMQ are reachable on the Compose network and use persistent volumes.

## Build the release images

Build and publish the two images from the same release. The release target adds an EF Core migration bundle at **/app/migrate**. Use immutable tags or image digests in the deployment environment.

~~~powershell
docker build --target release -f Api/Dockerfile -t registry.example.com/youmentor-api:1.2.3 .
docker build --target release -f NotificationService/Dockerfile -t registry.example.com/youmentor-notification:1.2.3 .
~~~

## Configure the production environment

Supply these variables through the deployment environment or an environment file outside the repository.

| Variables | Purpose |
|---|---|
| **API_IMAGE**, **NOTIFICATION_IMAGE** | Published release images |
| **POSTGRES_PASSWORD** | PostgreSQL bootstrap administrator password |
| **SESSIONS_DB_PASSWORD**, **NOTIFICATIONS_DB_PASSWORD**, **KC_DB_PASSWORD** | Passwords for the three database owners |
| **SESSIONS_APP_DB_PASSWORD**, **NOTIFICATIONS_APP_DB_PASSWORD** | Passwords for the API and notification runtime logins |
| **RABBITMQ_USER**, **RABBITMQ_PASSWORD** | RabbitMQ application login |
| **KEYCLOAK_ADMIN_USERNAME**, **KEYCLOAK_ADMIN_PASSWORD** | Initial Keycloak administrator |
| **KEYCLOAK_HOST** | Public DNS hostname, such as **auth.example.com**, without a scheme |
| **YOUMENTOR_OIDC_REDIRECT_URI** | Exact HTTPS callback URL allowed for the OIDC client |

Use generated passwords. Hex-encoded values work directly in the Compose connection strings. **API_PROXY_PORT** and **KEYCLOAK_PROXY_PORT** optionally change the loopback upstream ports from **5000** and **8080**.

Terminate HTTPS at the host proxy, forward the Keycloak hostname and protocol through overwritten **X-Forwarded-\*** headers, and restrict access to Keycloak administration routes at the proxy. The API must be able to resolve and reach the public Keycloak HTTPS hostname for OIDC discovery and signing keys. Keycloak imports the client and roles on first startup. Give actual users the relevant client role through Keycloak administration.

## Start or upgrade the deployment

~~~powershell
docker compose -p youmentor-prod -f docker-compose.yml -f docker-compose.prod.yml config --quiet
docker compose -p youmentor-prod -f docker-compose.yml -f docker-compose.prod.yml up -d --wait --wait-timeout 600
~~~

The second command runs the migration bundles as the database owners before starting the API and NotificationService. The running applications use **sessions_app** and **notifications_app** for database access.

Serialize releases that target the same database. For a phased or multi-replica rollout, start the infrastructure, run one migration job per database, wait for both to succeed, and then roll out the app services. For example, a release pipeline can use the same Compose files and run the commands below in order, stopping on any nonzero exit code.

~~~powershell
$composeArgs = @('-p', 'youmentor-prod', '-f', 'docker-compose.yml', '-f', 'docker-compose.prod.yml')
docker compose @composeArgs up -d --wait --wait-timeout 600 keycloak rabbitmq
docker compose @composeArgs run --rm --no-deps api-migrate
docker compose @composeArgs run --rm --no-deps notification-migrate
docker compose @composeArgs up -d --wait --no-deps api notification-service
~~~

Keep the schema compatible with the old application version while replicas are being replaced. For SQL review, use the same EF CLI version as the release image (10.0.4) to generate an idempotent script for each database instead of running its bundle. Run the following with the design-time connection settings configured for those projects.

~~~powershell
dotnet ef migrations script --idempotent --project Infrastructure --startup-project Api --output sessions.sql
dotnet ef migrations script --idempotent --project NotificationService --output notifications.sql
~~~

The release pipeline can apply each reviewed script with a single authorized database runner, then proceed to the application rollout.
