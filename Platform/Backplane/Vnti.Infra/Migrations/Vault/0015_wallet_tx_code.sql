-- ADR-027: the transaction code of the destination's current credential offer, protected at rest; e-mailed on request.
ALTER TABLE destination_draft ADD COLUMN wallet_tx_code_protected text NULL;
