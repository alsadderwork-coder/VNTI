-- ADR-027: OpenID4VP requests signed under the x509_hash prefix, fetched by request_uri, with an ECDH-ES
-- encrypted response (direct_post.jwt). The ephemeral private key is stored protected and purged with the request.
ALTER TABLE presentation_session ADD COLUMN audience_client_id text NULL;
ALTER TABLE presentation_session ADD COLUMN request_object text NULL;
ALTER TABLE presentation_session ADD COLUMN encryption_key_protected text NULL;
