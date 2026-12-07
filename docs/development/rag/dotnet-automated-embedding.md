# .NET Atlas automated embedding

Atlas automated embedding (generally available on Atlas since August 12, 2026) generates and maintains Voyage AI
embeddings for a text field. `$vectorSearch` accepts query text, so Memory and RAG no longer need an application
embedding generator or a caller-supplied dimension count.

This is a .NET mode. The Python provider remains bring-your-own-embedder. That difference is intentional for this
change and is recorded in `docs/spec/features/rag.md` and `docs/spec/features/memory.md`.

Opt-in automatic index setup and the Agent Framework version-range widening are separate changes. This mode uses
the existing explicit create/ensure/validate methods, so collection provisioning from that setup applies to the same
paths when both land. It does not widen the Agent Framework package range.

## Query and index shape

Application embeddings are unchanged: `$vectorSearch.queryVector` against a `type: "vector"` field.

Automated embedding:

```javascript
{
  fields: [
    { type: "autoEmbed", modality: "text", path: "<text-field>", model: "voyage-4" },
    { type: "filter", path: "<filter-field>" }
  ]
}
```

```javascript
{
  $vectorSearch: {
    index: "<index>",
    path: "<text-field>",
    query: { text: "<query text>" },
    model: "voyage-4",
    limit: 5,
    numCandidates: 50
  }
}
```

`query` and `queryVector` are mutually exclusive. The named model is sent on the query so index-time and query-time
stay aligned. `numDimensions` is optional (`256`, `512`, `1024`, `2048`); omitting it leaves the server default.
Supported models are `voyage-4`, `voyage-4-lite`, `voyage-4-large`, `voyage-code-4` (Atlas only), and
`voyage-code-3`.

Hybrid `$rankFusion` uses that stage as its vector input and the existing `$search` stage as its text input. Both
inputs receive the same query text.

Memory indexes `content` and does not write `content_embedding`. RAG indexes `ChunkTextFieldName` (default `text`).
`MongoDBMemoryIndexManager` and `MongoDBRAGIndexManager` create and validate the `autoEmbed` definition through the
shared `VectorSearchIndexEquivalence` path. An application-embedding definition rejects an `autoEmbed` field, and the
reverse.

## Local development

Automated embedding on Atlas Local requires the preview image. Images without the `preview` tag do not include it.

```shell
docker run --rm -p 27017:27017 \
  -e VOYAGE_API_KEY \
  mongodb/mongodb-atlas-local:preview
```

The key is a server setting. The .NET providers never see it. For a Voyage-issued key, also set
`EMBEDDING_PROVIDER_ENDPOINT=https://api.voyageai.com/v1/embeddings`. On dedicated Atlas (`M10+`), storage
auto-scaling must be enabled or embedding generation pauses when the disk fills.

The quickstart is `dotnet/samples/AutomatedEmbeddingQuickstart`.
