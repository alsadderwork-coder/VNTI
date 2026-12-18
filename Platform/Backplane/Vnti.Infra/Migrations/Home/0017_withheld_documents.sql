-- ADR-063 (walkthrough item 12): the hosting country's exceptions to sending documents ("CC:type", comma separated).
ALTER TABLE country_profile_entry ADD COLUMN withheld_documents text;
