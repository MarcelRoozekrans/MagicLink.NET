-- The hosted sample keeps its store in a database of its own. The container registers exactly the clients in its
-- settings and removes any other, so the two must not share a store.
CREATE DATABASE magiclink_hosted OWNER magiclink;
