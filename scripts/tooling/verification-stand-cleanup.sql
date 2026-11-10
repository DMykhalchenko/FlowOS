-- #10061 — removes everything the verification stand (tenant slug 'vstand', accounts @vstand.flowos.ua)
-- and a verification pass made under it. Test data only: the marker is the slug and the e-mail domain, and
-- nothing outside what they name is selected.
--
-- Raw SQL on purpose: there is no tenant deletion in the application (only a per-account privacy erase),
-- and this removes test rows, not domain state. Run through verification-stand-cleanup.ps1, which refuses
-- any target but a local database and staging, and rolls back unless told to apply.
--
-- Method: targets = the tenant id + the ids of the marker accounts. Every uuid column of every table is
-- scanned for a target; matching rows are deleted and THEIR ids join the targets, so a child that carries
-- neither a tenant nor an account (a row hanging off a deleted row by id) goes with its parent. Foreign keys
-- decide the order: a delete that violates one is retried on the next pass; a pass that deletes nothing ends
-- the run, and what is left is printed.
DO $$
DECLARE
    targets uuid[] := ARRAY[]::uuid[];
    deleted_total bigint := 0;
    pass_deleted bigint;
    n bigint;
    pass int := 0;
    r record;
    harvested uuid[];
    tenant_ids uuid[];
BEGIN
    SELECT coalesce(array_agg(id), ARRAY[]::uuid[]) INTO tenant_ids FROM platform.tenants WHERE slug = 'vstand';
    targets := tenant_ids;
    SELECT targets || coalesce(array_agg("Id"), ARRAY[]::uuid[]) INTO targets
        FROM public."AspNetUsers" WHERE "Email" LIKE '%@vstand.flowos.ua';

    RAISE NOTICE 'tenants: %, targets (tenant + accounts): %', coalesce(array_length(tenant_ids, 1), 0), coalesce(array_length(targets, 1), 0);
    IF coalesce(array_length(targets, 1), 0) = 0 THEN
        RAISE NOTICE 'nothing to remove';
        RETURN;
    END IF;

    LOOP
        pass := pass + 1;
        pass_deleted := 0;
        FOR r IN
            SELECT c.table_schema, c.table_name, c.column_name,
                   EXISTS (SELECT 1 FROM information_schema.columns k
                           WHERE k.table_schema = c.table_schema AND k.table_name = c.table_name
                             AND k.column_name IN ('id', 'Id') AND k.data_type = 'uuid') AS has_id,
                   (SELECT k.column_name FROM information_schema.columns k
                    WHERE k.table_schema = c.table_schema AND k.table_name = c.table_name
                      AND k.column_name IN ('id', 'Id') AND k.data_type = 'uuid' LIMIT 1) AS id_col
            FROM information_schema.columns c
            JOIN information_schema.tables t ON t.table_schema = c.table_schema AND t.table_name = c.table_name
            WHERE t.table_type = 'BASE TABLE' AND c.data_type = 'uuid'
              AND c.table_schema NOT IN ('pg_catalog', 'information_schema')
              AND c.table_name NOT LIKE '%EFMigrationsHistory%'
        LOOP
            BEGIN
                IF r.has_id THEN
                    EXECUTE format(
                        'WITH d AS (DELETE FROM %I.%I WHERE %I = ANY($1) RETURNING %I AS rid) '
                        'SELECT coalesce(array_agg(rid), ARRAY[]::uuid[]) FROM d',
                        r.table_schema, r.table_name, r.column_name, r.id_col)
                        INTO harvested USING targets;
                    n := coalesce(array_length(harvested, 1), 0);
                    IF n > 0 THEN
                        targets := targets || harvested;
                    END IF;
                ELSE
                    EXECUTE format('WITH d AS (DELETE FROM %I.%I WHERE %I = ANY($1) RETURNING 1) SELECT count(*) FROM d',
                        r.table_schema, r.table_name, r.column_name)
                        INTO n USING targets;
                END IF;
                IF n > 0 THEN
                    pass_deleted := pass_deleted + n;
                    RAISE NOTICE 'pass %: %.% (%) — % row(s)', pass, r.table_schema, r.table_name, r.column_name, n;
                END IF;
            EXCEPTION WHEN foreign_key_violation THEN
                NULL;
            END;
        END LOOP;
        deleted_total := deleted_total + pass_deleted;
        EXIT WHEN pass_deleted = 0 OR pass >= 25;
    END LOOP;

    IF EXISTS (SELECT 1 FROM public."AspNetUsers" WHERE "Email" LIKE '%@vstand.flowos.ua')
       OR EXISTS (SELECT 1 FROM platform.tenants WHERE slug = 'vstand') THEN
        RAISE EXCEPTION 'cleanup incomplete after % pass(es): the vstand tenant or an account is still there (a foreign key blocks it)', pass;
    END IF;
    RAISE NOTICE 'removed % row(s) in % pass(es)', deleted_total, pass;
END
$$;
