-- ADR-063 (walkthrough item 12): document types the destination asks for that the hosting country withholds from it.
ALTER TABLE destination_draft ADD COLUMN withheld_attachments text;
