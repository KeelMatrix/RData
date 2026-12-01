# Privacy

RData decodes caller-supplied streams in memory. The reader opens no data files, performs no network lookup and creates no diagnostic logs. Exceptions use fixed categories and may include offsets and numeric type identifiers. The host application controls its own logging and storage.

After a wholly successful non-NULL RDS read or a workspace containing at least one binding, the library calls the shared KeelMatrix.Telemetry activation and heartbeat methods for `rdata`. An empty frame with schema qualifies. Construction, NULL alone, empty workspaces, failed reads and cancellation produce no signal. The reader supplies no filename, object name, class, dimension, value, exception or custom payload.

The shared package manages opt-out precedence, local identity and queue storage, activation deduplication, weekly heartbeat cadence, retries and best-effort delivery. Set `KEELMATRIX_NO_TELEMETRY=1` before launching the process to disable telemetry. Delivery has no bearing on the returned data. [KeelMatrix.Telemetry 0.1.1 privacy contract](https://github.com/KeelMatrix/Telemetry/blob/5b580fcbdb25c900a2d9d1aaee621ef4e89904c1/PRIVACY.md)
