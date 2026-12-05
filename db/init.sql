CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL,
    CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId")
);

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261205153552_Initial') THEN
    CREATE EXTENSION IF NOT EXISTS btree_gist;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261205153552_Initial') THEN
    CREATE TABLE chargers (
        id integer NOT NULL,
        name character varying(100) NOT NULL,
        location character varying(200) NOT NULL,
        power_kw numeric(5,1) NOT NULL,
        connector_type character varying(20) NOT NULL,
        CONSTRAINT pk_chargers PRIMARY KEY (id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261205153552_Initial') THEN
    CREATE TABLE reservations (
        id uuid NOT NULL,
        charger_id integer NOT NULL,
        client_id uuid NOT NULL,
        start_utc timestamp with time zone NOT NULL,
        end_utc timestamp with time zone NOT NULL,
        status character varying(20) NOT NULL,
        created_at_utc timestamp with time zone NOT NULL,
        cancelled_at_utc timestamp with time zone,
        CONSTRAINT pk_reservations PRIMARY KEY (id),
        CONSTRAINT fk_reservations_chargers_charger_id FOREIGN KEY (charger_id) REFERENCES chargers (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261205153552_Initial') THEN
    INSERT INTO chargers (id, connector_type, location, name, power_kw)
    VALUES (1, 'Type 2', 'Level -1, bay 12', 'Charger A1', 11.0);
    INSERT INTO chargers (id, connector_type, location, name, power_kw)
    VALUES (2, 'Type 2', 'Level -1, bay 14', 'Charger A2', 11.0);
    INSERT INTO chargers (id, connector_type, location, name, power_kw)
    VALUES (3, 'Type 2', 'Level -2, bay 3', 'Charger B1', 22.0);
    INSERT INTO chargers (id, connector_type, location, name, power_kw)
    VALUES (4, 'CCS', 'Ground floor, entrance', 'Fast charger C1', 50.0);
    INSERT INTO chargers (id, connector_type, location, name, power_kw)
    VALUES (5, 'CCS', 'Ground floor, entrance', 'Fast charger C2', 150.0);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261205153552_Initial') THEN
    CREATE INDEX ix_reservations_charger_id ON reservations (charger_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261205153552_Initial') THEN
    CREATE INDEX ix_reservations_client_id_start_utc ON reservations (client_id, start_utc);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261205153552_Initial') THEN
    ALTER TABLE reservations
        ADD CONSTRAINT ck_reservations_end_after_start
            CHECK (end_utc > start_utc),
        ADD CONSTRAINT ck_reservations_duration
            CHECK (end_utc - start_utc BETWEEN interval '1 hour' AND interval '6 hours'),
        ADD CONSTRAINT ck_reservations_whole_hours
            CHECK (mod(extract(epoch FROM end_utc - start_utc)::bigint, 3600) = 0),
        ADD CONSTRAINT ck_reservations_start_aligned
            CHECK (mod(extract(epoch FROM start_utc)::bigint, 1800) = 0),
        ADD CONSTRAINT ck_reservations_status
            CHECK (status IN ('Active', 'Cancelled'));
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261205153552_Initial') THEN
    ALTER TABLE reservations
        ADD CONSTRAINT ex_reservations_no_overlap
            EXCLUDE USING gist (
                charger_id WITH =,
                tstzrange(start_utc, end_utc, '[)') WITH &&
            ) WHERE (status = 'Active');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261205153552_Initial') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261205153552_Initial', '10.0.15');
    END IF;
END $EF$;
COMMIT;

