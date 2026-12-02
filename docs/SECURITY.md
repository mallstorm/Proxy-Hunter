# Implemented restrictions and remaining work

Endpoint credentials are rejected. HTTPS downloads require normal hostname/chain validation, block redirects, avoid system proxy, resolve public IPv4 before connecting to the checked address, and cap time/size. Saved URLs reject query strings/userinfo/fragments; URL paths must not contain secrets. IPv6-only source downloads are unsupported. Local TLS tests inject a loopback policy and a private root only in the test process. No global trust store or system proxy setting is altered.

No credential storage exists, hence DPAPI handling remains unimplemented. Source addresses are not a trust guarantee. Proxy traffic, anonymity, scanner, gateway, system proxy restoration and full security acceptance are unimplemented. Preview artifacts are unsigned. Profile/data backups contain paths and source metadata and should be treated as private data.
