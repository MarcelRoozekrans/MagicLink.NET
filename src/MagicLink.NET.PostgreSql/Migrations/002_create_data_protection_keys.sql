-- MagicLink.NET PostgreSQL store, version 2: the ASP.NET Core Data Protection key ring, for a host that keeps it in
-- the store with PersistKeysToMagicLinkStore. Each row holds one key element as Data Protection writes it, encrypted
-- when the host protects its keys, for example with a certificate. Rows are only added; the framework reads them all.

CREATE TABLE magiclink.data_protection_keys (
    id            bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    friendly_name text NULL,
    xml           text NOT NULL,
    created_at    timestamptz NOT NULL DEFAULT now()
);
