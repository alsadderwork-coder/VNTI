-- Reconsideration (FR-APP-014): an application may carry an initial decision and one reconsideration decision.
ALTER TABLE decision ADD COLUMN stage text NOT NULL DEFAULT 'Initial' CHECK (stage IN ('Initial', 'Reconsideration'));
ALTER TABLE decision DROP CONSTRAINT decision_application_id_key;
ALTER TABLE decision ADD CONSTRAINT uq_decision_application_stage UNIQUE (application_id, stage);
