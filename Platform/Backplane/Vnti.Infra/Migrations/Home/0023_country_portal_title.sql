-- ADR-081 (Ahmad, 25 December 2026): the title each country gave its portal, for its traveller pages and the app.
ALTER TABLE country_profile_entry
    ADD COLUMN portal_title text NULL CHECK (length(portal_title) <= 60),
    ADD COLUMN portal_title_ar text NULL CHECK (length(portal_title_ar) <= 60);

-- A card is printed only when its holder orders it with a delivery address, so there is no automatic printing to choose.
ALTER TABLE country_profile_entry DROP COLUMN card_issue;
