-- Runs once, when the PostgreSQL data volume is first initialized (docker-entrypoint-initdb.d).
-- Database-per-service on one server: the API uses "taskflow" (POSTGRES_DB), the Notifications service its own database.
-- The migrator would also create it if missing; creating it here keeps ownership and intent explicit.
CREATE DATABASE taskflow_notifications;
