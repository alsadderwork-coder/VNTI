-- ADR-098: the cities each member keeps for the address form, filled by the country's own profile message.
ALTER TABLE country_profile_entry ADD COLUMN cities_json text NULL;
