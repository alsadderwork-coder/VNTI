-- ADR-026: the destination's current OpenID4VCI credential offer, shown only to the signed-in traveller.
ALTER TABLE destination_draft ADD COLUMN wallet_offer text NULL;
