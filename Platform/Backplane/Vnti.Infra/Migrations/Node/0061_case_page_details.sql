-- ADR-090: the matrix a case's risk level was read from, as it was at the assessment (size, levels, labels), and the
-- employers the traveller replaced (encrypted like the package). Both stay empty for what happened before this version.
ALTER TABLE destination_application ADD COLUMN risk_grid_json text NULL;
ALTER TABLE destination_application ADD COLUMN previous_employers_protected text NULL;
