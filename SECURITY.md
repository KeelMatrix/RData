# Security Policy

## Reporting a Vulnerability

Report vulnerabilities privately to keelmatrix@gmail.com or through a private GitHub security advisory for KeelMatrix/RData. Include the affected version, runtime, impact and a minimal synthetic input when possible. Keep vulnerability details out of public issues and confidential datasets out of reports.

## Supported Versions

Security fixes target the latest maintained release line.

## Reading untrusted files

The parser admits a bounded data-only profile. It has no R interpreter, type resolver, deserialization hooks or external references. Malformed input produces a whole-operation failure. Applications can lower the byte, depth, element, node, attribute and string limits using `RDataReadOptions`. A limit error identifies the configured ceiling without quoting file data. Applications own admission concurrency and timeouts on their input streams. Cancellation cannot interrupt a blocking synchronous read.
