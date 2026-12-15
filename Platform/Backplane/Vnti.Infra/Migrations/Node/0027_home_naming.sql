-- ADR-031 follow-up: the code no longer says "hub"; the traveller's home service owns the draft and the sign-in state.
-- Column renames only; data and constraints are kept.
ALTER TABLE destination_application RENAME COLUMN hub_draft_id TO home_draft_id;
ALTER TABLE wallet_authorization RENAME COLUMN hub_state_hash TO home_state_hash;
