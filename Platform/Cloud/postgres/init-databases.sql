-- Local stack only: one database per store (ADR-003); each member runs its own home service (ADR-031).
-- vnti_home_jm is created by POSTGRES_DB.
CREATE DATABASE vnti_vault_jm;
CREATE DATABASE vnti_home_tt;
CREATE DATABASE vnti_vault_tt;
CREATE DATABASE vnti_node_jm;
CREATE DATABASE vnti_node_tt;
