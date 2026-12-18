-- ADR-061 decision 8: the first-visit mark becomes "partially verified for this country", cleared at the first recorded entry.
ALTER TABLE authorisation RENAME COLUMN first_visit TO partially_verified;
