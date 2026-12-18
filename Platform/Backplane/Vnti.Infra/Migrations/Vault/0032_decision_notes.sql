-- ADR-063 (walkthrough item 13): the destination's decision reason (code, label) and the note to the traveller (encrypted).
ALTER TABLE destination_draft ADD COLUMN decision_reason_code text;
ALTER TABLE destination_draft ADD COLUMN decision_reason_label_json text;
ALTER TABLE destination_draft ADD COLUMN decision_note_protected text;
