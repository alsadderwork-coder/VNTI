-- ADR-045: library state of products and reusable blocks across their versions (as AMAN's workflow headers):
-- offered or not, archived, classifications. Versions keep their own immutability triggers.
CREATE TABLE workflow_library_item (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    country_code text NOT NULL CHECK (country_code = '{{country_code}}'),
    kind text NOT NULL CHECK (kind IN ('product', 'block')),
    code text NOT NULL,
    active boolean NOT NULL,
    archived boolean NOT NULL DEFAULT false,
    classifications_json text NOT NULL DEFAULT '[]',
    updated_by text NOT NULL,
    updated_at timestamptz NOT NULL,
    UNIQUE (kind, code),
    -- Only a product that takes no applications may be archived.
    CHECK (NOT (archived AND active AND kind = 'product'))
);

INSERT INTO workflow_library_item (id, version, country_code, kind, code, active, updated_by, updated_at)
SELECT gen_random_uuid(), 1, '{{country_code}}', 'product', product_code, true, 'migration', now()
FROM (SELECT DISTINCT product_code FROM product_version) p;

INSERT INTO workflow_library_item (id, version, country_code, kind, code, active, updated_by, updated_at)
SELECT gen_random_uuid(), 1, '{{country_code}}', 'block', code, true, 'migration', now()
FROM (SELECT DISTINCT code FROM workflow_block) b;

-- ADR-045: the built-in supervisor role may return or terminate a run (workflow.control).
UPDATE staff_role
SET permissions_json = left(permissions_json, length(permissions_json) - 1) || ',"workflow.control"]', updated_by = 'migration', updated_at = now()
WHERE code = 'supervisor' AND built_in AND permissions_json LIKE '[_%]' AND permissions_json <> '[]' AND permissions_json NOT LIKE '%"workflow.control"%';
