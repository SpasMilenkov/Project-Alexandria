-- The old index let live folders in Home share a name, and the new one can't be built while they do.
-- A system folder keeps its name, then the oldest folder. The others become "Name (2)" and up.
DO $$
DECLARE
    duplicate RECORD;
    counter   INT;
    suffix    TEXT;
    candidate TEXT;
BEGIN
    FOR duplicate IN
        SELECT ranked."Id", ranked."OwnerId", ranked."ParentId", ranked."Name"
        FROM (
            SELECT d."Id", d."OwnerId", d."ParentId", d."Name", d."CreatedAt",
                   ROW_NUMBER() OVER (
                       PARTITION BY d."OwnerId", d."ParentId", d."Name"
                       ORDER BY d."SystemKind" IS NULL, d."CreatedAt", d."Id"
                   ) AS place
            FROM "Directories" d
            WHERE d."DeletedAt" IS NULL
        ) ranked
        WHERE ranked.place > 1
        ORDER BY ranked."CreatedAt", ranked."Id"
    LOOP
        counter := 2;

        LOOP
            suffix := ' (' || counter || ')';
            -- Names are limited to 255 characters, so a long one loses its end
            candidate := left(duplicate."Name", 255 - length(suffix)) || suffix;

            EXIT WHEN NOT EXISTS (
                SELECT 1
                FROM "Directories" d
                WHERE d."OwnerId" = duplicate."OwnerId"
                  AND d."ParentId" IS NOT DISTINCT FROM duplicate."ParentId"
                  AND d."Name" = candidate
                  AND d."DeletedAt" IS NULL
            );

            counter := counter + 1;
        END LOOP;

        UPDATE "Directories"
        SET "Name" = candidate, "UpdatedAt" = NOW()
        WHERE "Id" = duplicate."Id";
    END LOOP;
END;
$$;
