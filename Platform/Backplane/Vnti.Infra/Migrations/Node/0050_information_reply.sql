-- O37: an information request names the documents to upload and the form to fill in; the traveller's form answers.
ALTER TABLE information_request ADD COLUMN documents_json text NULL;
ALTER TABLE information_request ADD COLUMN form_json text NULL;
ALTER TABLE information_request ADD COLUMN answers_json text NULL;
