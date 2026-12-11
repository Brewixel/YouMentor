\getenv sessions_password SESSIONS_DB_PASSWORD
\getenv notifications_password NOTIFICATIONS_DB_PASSWORD
\getenv keycloak_password KC_DB_PASSWORD
\getenv create_runtime_roles CREATE_RUNTIME_ROLES

-- Keep the existence checks and the CREATE statements together across bootstrap sessions.
SELECT pg_advisory_lock(hashtext('youmentor.database.bootstrap'));

DO $$
DECLARE
    existing_database text;
    existing_owner text;
BEGIN
    SELECT datname, pg_get_userbyid(datdba)
    INTO existing_database, existing_owner
    FROM pg_database
    WHERE datname IN ('sessions', 'notifications', 'keycloak')
        AND pg_get_userbyid(datdba) <> datname || '_owner'
    LIMIT 1;

    IF FOUND THEN
        RAISE EXCEPTION 'Database % is owned by %. Transfer ownership of the database and its application objects to %_owner before starting this stack.',
            existing_database, existing_owner, existing_database;
    END IF;
END $$;

SELECT format('CREATE ROLE %I LOGIN PASSWORD %L', owner_name, password)
FROM (VALUES
    ('sessions_owner', :'sessions_password'),
    ('notifications_owner', :'notifications_password'),
    ('keycloak_owner', :'keycloak_password')
) AS owners(owner_name, password)
WHERE NOT EXISTS (SELECT FROM pg_roles WHERE rolname = owners.owner_name)
\gexec

SELECT format('CREATE DATABASE %I OWNER %I', database_name, owner_name)
FROM (VALUES
    ('sessions', 'sessions_owner'),
    ('notifications', 'notifications_owner'),
    ('keycloak', 'keycloak_owner')
) AS databases(database_name, owner_name)
WHERE NOT EXISTS (SELECT FROM pg_database WHERE datname = databases.database_name)
\gexec

\if :create_runtime_roles
    \getenv sessions_app_password SESSIONS_APP_DB_PASSWORD
    \getenv notifications_app_password NOTIFICATIONS_APP_DB_PASSWORD

    SELECT format('CREATE ROLE %I LOGIN PASSWORD %L', role_name, password)
    FROM (VALUES
        ('sessions_app', :'sessions_app_password'),
        ('notifications_app', :'notifications_app_password')
    ) AS app_roles(role_name, password)
    WHERE NOT EXISTS (SELECT FROM pg_roles WHERE rolname = app_roles.role_name)
    \gexec

    \connect sessions
    GRANT CONNECT ON DATABASE sessions TO sessions_app;
    GRANT USAGE ON SCHEMA public TO sessions_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO sessions_app;
    GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO sessions_app;
    ALTER DEFAULT PRIVILEGES FOR ROLE sessions_owner IN SCHEMA public
        GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO sessions_app;
    ALTER DEFAULT PRIVILEGES FOR ROLE sessions_owner IN SCHEMA public
        GRANT USAGE, SELECT ON SEQUENCES TO sessions_app;

    \connect notifications
    GRANT CONNECT ON DATABASE notifications TO notifications_app;
    GRANT USAGE ON SCHEMA public TO notifications_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO notifications_app;
    GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO notifications_app;
    ALTER DEFAULT PRIVILEGES FOR ROLE notifications_owner IN SCHEMA public
        GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO notifications_app;
    ALTER DEFAULT PRIVILEGES FOR ROLE notifications_owner IN SCHEMA public
        GRANT USAGE, SELECT ON SEQUENCES TO notifications_app;
\endif
