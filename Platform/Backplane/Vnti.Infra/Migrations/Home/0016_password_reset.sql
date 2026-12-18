-- ADR-063 (walkthrough item 1): single-use password reset code (hash|expiry|attempts).
ALTER TABLE user_account ADD COLUMN password_reset_hash text;
