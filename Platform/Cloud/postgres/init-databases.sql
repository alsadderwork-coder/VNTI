-- Local stack only: one database per store (ADR-003); each member runs its own home service (ADR-031).
-- All eight demo countries get databases; only the countries in VNTI_COUNTRIES are migrated and run (ADR-033 D1).
-- vnti_home_jm is created by POSTGRES_DB.
CREATE DATABASE vnti_vault_jm;
CREATE DATABASE vnti_home_tt;
CREATE DATABASE vnti_vault_tt;
CREATE DATABASE vnti_node_jm;
CREATE DATABASE vnti_node_tt;
CREATE DATABASE vnti_home_bb;
CREATE DATABASE vnti_vault_bb;
CREATE DATABASE vnti_node_bb;
CREATE DATABASE vnti_home_gy;
CREATE DATABASE vnti_vault_gy;
CREATE DATABASE vnti_node_gy;
CREATE DATABASE vnti_home_bs;
CREATE DATABASE vnti_vault_bs;
CREATE DATABASE vnti_node_bs;
CREATE DATABASE vnti_home_ht;
CREATE DATABASE vnti_vault_ht;
CREATE DATABASE vnti_node_ht;
CREATE DATABASE vnti_home_sr;
CREATE DATABASE vnti_vault_sr;
CREATE DATABASE vnti_node_sr;
CREATE DATABASE vnti_home_bz;
CREATE DATABASE vnti_vault_bz;
CREATE DATABASE vnti_node_bz;
