-- Local stack only: one database per store (ADR-003); each member runs its own home service (ADR-031).
-- vnti_home_sa is created by POSTGRES_DB.
CREATE DATABASE vnti_vault_sa;
CREATE DATABASE vnti_home_ae;
CREATE DATABASE vnti_vault_ae;
CREATE DATABASE vnti_node_sa;
CREATE DATABASE vnti_node_ae;
