# ADR-0005: Local disk document storage behind an interface

- **Status:** Accepted (2026-12-17). Proposed 2026-12-15; accepted when the Phase 2 design gate passed.
- **Deciders:** solution-architect (proposal); product owner (approval).
- **Related:** H14, Q12, DOM-25…28, S9, S19, B11; NFR-07, NFR-12j, NFR-12k; design.md HLD-6.10.

## Context

Documents are evidence: typed, never deleted or overwritten, attached completely or not at all (DOM-25–28). PDF, JPG and PNG up to 10 MB (10,485,760 bytes) are accepted; HEIC is not (S19). A 10 MB upload must be stored and listed within 3 s, an oversize file refused within 300 ms of its headers, and a download must start within 300 ms (NFR-12j, 12k). H14 chose local disk plus database metadata over database BLOBs (Q12). The repository lives in a OneDrive-synced folder.

## Decision

1. **Port** `IDocumentStore` in Application: write a stream and get a storage key; open a read stream by key. One adapter in Infrastructure: **local disk**, root folder from configuration, default under `%LOCALAPPDATA%\ProtectYou\documents` (outside the repository and OneDrive).
2. **Streaming** both ways; Kestrel request size limit just above 10 MB; the browser refuses oversize files before sending. *(Amended 2026-12-15, SA-04:)* repairer messages may carry several documents up to a per-message maximum from the business-defaults configuration; their endpoints' request limit is derived from that maximum at start-up (maximum × 10 MB plus the longest message text), each file still obeys the 10 MB rule, and the message with all its documents is all-or-nothing under point 4.
3. **Type by content sniffing** (PDF, JPEG, PNG signatures) plus the size rule, using limits from the business-defaults configuration; the original file name is metadata only, never a path.
4. **Write-then-commit:** the file is written under a generated storage key first; then the metadata row and its audit event are committed in one transaction. A file is **invisible until its row exists**. If the transaction fails, the file is deleted; a start-up sweep removes any stored file without a row.
5. No delete or overwrite operation exists on the port or in the API. Downloads require authentication and are served with the stored content type and `X-Content-Type-Options: nosniff`.

## Consequences

- All-or-nothing filing without distributed transactions (DOM-28); a crash between file write and commit leaves only an invisible orphan, cleaned at start-up.
- The database stays small and backups of metadata stay quick; files stream efficiently.
- Swapping in object storage (production, S9) means a new adapter, not a design change.
- The file store and database can drift if someone edits the folder by hand; out of scope for a demo.
- Virus scanning and classification remain Later (DOM-29).

## Alternatives considered

- **Database BLOB / `bytea`**: atomic for free, but buffers 10 MB values through EF Core, bloats the database and is a poor path to object storage (Q12).
- **Files inside the repository folder**: OneDrive would sync every upload and Windows file locks could slow writes.
- **Write to a temporary file and rename after commit**: a rename failure after commit would leave a row pointing at nothing; write-before-commit fails safe instead.
