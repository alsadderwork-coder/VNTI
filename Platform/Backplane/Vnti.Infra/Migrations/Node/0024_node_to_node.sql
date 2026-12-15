-- ADR-031: no hub. Each application remembers the traveller's home service that sent it; status goes back there
-- and only that service may send further messages about it.
ALTER TABLE destination_application ADD COLUMN home_deployment text NOT NULL DEFAULT '' CHECK (home_deployment = '' OR home_deployment ~ '^home:[A-Z]{2}$');
ALTER TABLE destination_application ALTER COLUMN home_deployment DROP DEFAULT;
ALTER TABLE home_attestation_case ADD COLUMN home_deployment text NOT NULL DEFAULT '';
ALTER TABLE home_attestation_case ALTER COLUMN home_deployment DROP DEFAULT;
-- Cross-border requests travel through the traveller's home service: remember which one, answers go back to it.
ALTER TABLE cross_border_request ADD COLUMN relay_deployment text NOT NULL DEFAULT '';
ALTER TABLE cross_border_request ALTER COLUMN relay_deployment DROP DEFAULT;
-- Wallet sign-in goes to the traveller's own home service: the wallet names the country in the pushed request.
ALTER TABLE wallet_authorization ADD COLUMN home_country text NULL CHECK (home_country IS NULL OR home_country ~ '^[A-Z]{2}$');
