# Current source storage

SQLite user_version 4. local_sources: UUID id, display name, absolute local path, protocol enum, enabled flag. remote_sources: UUID id, unique URL/protocol pair, last attempt/success UTC timestamps, valid/inserted counts of the last success and a fixed error code. Remote lists are capped at 1,000 entries, local lists separately at 1,000. The enabled flag is not yet exposed in UI. HTTPS sources store no query strings or credentials. This internal schema is not a signed remote registry or a verified SiteScope exchange format.

TXT supports one host:port (with selected protocol hint) or protocol://host:port per line. Credentials are rejected. IPv6 must be bracketed. Empty/invalid lines are counted as skipped; duplicate canonical identities count separately. No CSV/JSON import/export yet.
