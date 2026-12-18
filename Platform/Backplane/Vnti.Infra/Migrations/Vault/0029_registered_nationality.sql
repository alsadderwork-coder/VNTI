-- ADR-063 (walkthrough item 2): the nationality chosen when the account was created.
ALTER TABLE traveller ADD COLUMN registered_nationality text;
