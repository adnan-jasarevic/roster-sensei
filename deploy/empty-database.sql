-- Empties the public schema so a backup can be restored into it, also when the database has newer tables
-- than the backup. Run it in the same transaction as the restore. It drops what is inside the schema and
-- not the schema itself, so it only needs the role that owns the tables, and the schema's owner, its
-- permissions and any extensions stay as they are.
SET client_min_messages = warning;

DO $$
DECLARE
  command text;
BEGIN
  -- The list is complete before the first drop. Tables go first and take their sequences and keys along.
  FOREACH command IN ARRAY ARRAY(
    SELECT format('DROP %s IF EXISTS %s CASCADE', o.type, o.identity)
    FROM pg_depend d
    CROSS JOIN LATERAL pg_identify_object(d.classid, d.objid, 0) o
    WHERE d.refclassid = 'pg_namespace'::regclass
      AND d.refobjid = 'public'::regnamespace
      AND d.deptype = 'n'
      AND d.classid <> 'pg_extension'::regclass
      AND NOT EXISTS (
        SELECT FROM pg_depend e WHERE e.classid = d.classid AND e.objid = d.objid AND e.deptype = 'e')
    ORDER BY o.type <> 'table', o.identity)
  LOOP
    EXECUTE command;
  END LOOP;
END
$$;
