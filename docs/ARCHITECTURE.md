# Current architecture

Core owns immutable endpoint types and normalization. Infrastructure owns SQLite catalog/migrations, exclusive profile lease and restricted HTTPS TXT fetching. Desktop owns WPF event composition and paging (200 rows). A bounded 4 MiB import is normalized before database writes. SQLite uses transactions, a per-catalog writer semaphore, WAL and keyset pagination. Profile lease prevents the application opening one profile twice. Connections and streams are scoped; profile ownership lasts until exit. Source result writes currently follow endpoint insertion in a separate transaction.

The requested Engine, scheduler, protocol validation, gateway and rotation are not implemented. UI composition currently uses code-behind rather than the requested completed MVVM design; this remains technical debt.
