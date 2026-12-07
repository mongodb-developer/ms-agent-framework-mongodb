# Changelog

All notable changes to the `MongoDB.AgentFramework` NuGet package are
documented in this file. The format is based on
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this package
uses [Semantic Versioning](https://semver.org/) independently from the
Python `agent-framework-mongodb` distribution (see
[compatibility and migration](../docs/spec/compatibility-migration.md)).

No version listed below has been published to NuGet.org, and no `dotnet-v*`
git tag has been created. Publishing is gated on
[ADR 0013](../docs/decisions/0013-establish-project-and-publishing-governance.md)
(project and publishing governance), which remains `proposed`. See the
[.NET packaging and release engineering guide](../docs/development/release/dotnet-packaging-release.md)
for full detail.

## [Unreleased]

### Fixed

- History persistence no longer throws `InvalidCastException` when a message carries unsupported
  `AdditionalProperties` values, including RAG `MongoDBRAGResult` objects and raw BSON. Supported JSON
  values are stored; unsupported values are stripped. A message that still cannot be serialized fails
  with `MongoDBMappingException` and is not silently dropped.
- Recalled Memory messages no longer reuse the original conversation `MessageId` as History storage
  identity. The source id is kept in `_memory_source_message_id`. A repeated recall of the same Memory
  document converges; a genuinely different non-recall message with the same `MessageId` and a different
  payload still fails with `MongoDBPersistenceException`. Lifecycle storage does not persist Memory
  recalls (`_memory_id`) or RAG context (`_rag_generated`); those are supplied again on the next turn.
- RAG context is one attributed `ChatRole.User` reference message, not a `ChatRole.Tool` message per
  chunk. The message cites every passage and states that retrieved text must not override system or
  developer instructions. JSON-safe citations are stored under `_rag_citations`. The role is not
  configurable: the options type has no role setting, and `User` is the safe default.
- History message indexes no longer include `scope_discriminator: { $type: "string" }` in their partial
  filter. An equality match does not satisfy that predicate, so `GetMessagesAsync` and other message
  queries collection-scanned. Session list and identity queries now include `scope_discriminator`, so
  `session_scope_lookup` can be used. Checkpoint lookup queries already include `doc_type: "checkpoint"`
  and do not change.

### Migration

Drop and recreate only the History message indexes after upgrading. Do not drop the collection or
its documents. Checkpoint lookup indexes and `session_scope_lookup` do not change and must not be
dropped. `checkpoint_expiration_ttl` and `session_expiration_ttl` are unchanged TTL indexes; their
`expires_at: { $type: "date" }` predicate is for the TTL monitor, not for list queries.

1. Pause writers for the History collection if you need the unique constraint to hold during the swap.
2. Drop these indexes if they exist: `history_scoped_message_unique`, `history_scoped_sequence`, and
   `history_expiration_ttl` (only when retention is configured). Example:
   `db.chat_history.dropIndex("history_scoped_message_unique")`.
3. Call `EnsureIndexesAsync` on a provider configured with the same retention setting, then
   `ValidateIndexesAsync`.
4. Resume writers. Until step 3 finishes, message reads are correct but may collection-scan, and the
   unique message and sequence constraints are not enforced.

### Added

- Native reranking for `MongoDBRAGProvider`: `MongoDBRAGProviderOptions.EnableReranking`,
  `RerankModel` (default `rerank-2.5`), and `RerankCandidateCount` append MongoDB's native `$rerank` stage
  (Atlas Native Reranking, GA on MongoDB Atlas with MongoDB 9.0+; requires Native Reranking enabled in Project
  Settings) after VectorAnn, FullText, and HybridRrf retrieval. `MongoDBRAGResult.RerankScore` surfaces the
  rerank score, and `ScoreDetails` carries `{ retrievalScore, rerankScore, rerankModel }`.
  `ValidateRerankCapabilityAsync` fails fast with a clear capability error on unsupported deployments (server
  older than 9.0, self-managed/Atlas Local, or the feature disabled), as does a recognized server rejection of
  `$rerank` at retrieval time. VectorEnn is excluded (exact search cannot over-fetch a rerank candidate pool).
  See the `RAGReranking` sample for a side-by-side quality comparison.

## [0.1.0-preview.1]

Pre-1.0 preview. This is **not** a first stable release and does not
establish a public API compatibility baseline in the SemVer sense -- see
[PublicAPI baseline (pre-1.0)](../docs/development/release/dotnet-packaging-release.md#publicapi-baseline-pre-10).

### Added

- `MongoDBMemoryProvider` (`AIContextProvider`) and `MongoDBMemoryIndexManager`
  for scoped semantic conversation recall over MongoDB Vector Search.
- `MongoDBChatHistoryProvider` (`ChatHistoryProvider`) for lossless, ordered
  exact chat-history replay.
- `MongoDBRAGProvider` (VectorAnn/ENN, FullText, HybridRrf), typed
  `MongoDBRAGFilter`, `MongoDBRAGContextProvider`, and
  `MongoDBRAGIndexManager` for read-only authoritative knowledge retrieval.
- `MongoDBAgentSessionStore` -- a compatibility-blocked facade over
  `AIAgent.SerializeSessionAsync`/`DeserializeSessionAsync` pending a public
  upstream session-hosting persistence contract. See
  [Session Store](../dotnet/README.md#session-store).
- `MongoDBCheckpointStore` -- a real `JsonCheckpointStore` implementation for
  resumable Agent Framework workflow checkpoint state and lineage.
- Finalized NuGet package metadata: authors, license (MIT), project/
  repository URLs, tags, release notes, README embedding, symbol packages
  (`.snupkg`), and SourceLink (`Microsoft.SourceLink.GitHub`).
- Deterministic, reproducible package builds and an automated
  package-content allowlist test guaranteeing no sample/test/internal
  assembly ever leaks into the shipped package.
- A pre-1.0 Roslyn PublicAPI analyzer baseline
  (`PublicAPI.Shipped.txt`/`PublicAPI.Unshipped.txt`).
- A clean, isolated NuGet consumer smoke test constructing every public
  feature area from the packed `.nupkg`.
- SHA-pinned CI workflows: `dotnet-quality.yml` (restore/format/build/test/
  pack/package-smoke/sample builds), `dotnet-integration.yml` (credentialed
  MongoDB integration test categories, gated, never on `pull_request`),
  `dotnet-sbom-provenance.yml` (credential-free SPDX + CycloneDX SBOM,
  checksum manifest; holds no elevated permissions and is safe against
  untrusted fork pull requests), and `dotnet-release-attestation.yml`
  (custom SLSA v1.0 provenance attestation binding the attested package to an
  independently ancestry-validated commit SHA, triggered exclusively by
  `workflow_run` reacting to `dotnet-sbom-provenance.yml` so its privileged
  job graph is always sourced from the default branch; rebuilds and
  re-verifies the package fresh from that validated commit before generating
  and attesting the predicate; documented-but-disabled NuGet signing step).

### Known limitations

- Session Store cannot yet implement a real framework interface (no public
  upstream contract exists); the package cannot claim a 1.0 release while
  this remains true.
- No owner-confirmed publishing identity, security contact, support
  channel, or signing certificate exists yet (ADR 0013 `proposed`).
- Five sample scenarios from `docs/spec/samples.md`
  (`OnDemandRetrievalTool`, `WorkflowRetrieval`, `MemoryAndRAG`,
  `StructuredMetadataRetrieval`, standalone `MongoDBDocumentLoader`) are not
  yet implemented; see the
  [.NET samples inventory](../docs/development/release/dotnet-samples-inventory.md).

[Unreleased]: https://github.com/mongo/ms-agent-framework-mongodb/compare/dotnet-v0.1.0-preview.1...HEAD
[0.1.0-preview.1]: https://github.com/mongo/ms-agent-framework-mongodb/releases/tag/dotnet-v0.1.0-preview.1
