-- 0003 catalogue mirror (FR-CAT). Read-only copies of products published by the nodes.

CREATE TABLE catalogue_entry (
    id uuid PRIMARY KEY,
    destination text NOT NULL,
    product_code text NOT NULL,
    product_version integer NOT NULL,
    name text NOT NULL,
    publication_json text NOT NULL,
    current boolean NOT NULL,
    published_at timestamptz NOT NULL,
    UNIQUE (destination, product_code, product_version)
);
