using MongoDB.AgentFramework.Internal;

namespace MongoDB.AgentFramework;

/// <summary>
/// An immutable, structured Vector Search index definition: either an application-supplied embedding field
/// (<c>type: "vector"</c>, with dimensions) or an Atlas automated-embedding text field (<c>type: "autoEmbed"</c>,
/// with a named model and no required dimensions), plus every field path that must be independently declared as a
/// Vector Search <c>type: "filter"</c> field. Used both for Memory's fixed scope-filter definition and for RAG's
/// Vector Search (and Hybrid's vector branch) definition, where every
/// <see cref="MongoDBRAGProviderOptions.MandatoryFilter"/> field reference must appear in
/// <see cref="FilterFieldPaths"/> (docs/spec/features/index-management.md and rag.md's field-path validation
/// requirement). The application-embedding constructor is unchanged.
/// </summary>
public sealed record MongoDBVectorSearchIndexDefinition
{
    /// <summary>Initializes an immutable Vector Search index definition.</summary>
    /// <param name="indexName">The Vector Search index name.</param>
    /// <param name="vectorFieldName">The indexed embedding field path.</param>
    /// <param name="vectorDimensions">The indexed vector dimension count. Must be positive.</param>
    /// <param name="similarity">
    /// The indexed similarity function (<c>cosine</c>, <c>dotProduct</c>, or <c>euclidean</c>), or
    /// <see langword="null"/> to skip similarity comparison (used by callers, such as Hybrid's <c>$rankFusion</c>,
    /// for which a mismatched similarity metric does not break correctness the way it would for a raw-score-based
    /// caller).
    /// </param>
    /// <param name="filterFieldPaths">
    /// Field paths that must be independently declared as Vector Search <c>type: "filter"</c> fields. Defaults to
    /// none.
    /// </param>
    public MongoDBVectorSearchIndexDefinition(
        string indexName,
        string vectorFieldName,
        int vectorDimensions,
        string? similarity = null,
        IReadOnlyList<string>? filterFieldPaths = null)
    {
        IndexName = Internal.IndexName.Validate(indexName, nameof(indexName));
        VectorFieldName = FieldPath.Validate(vectorFieldName, nameof(vectorFieldName));
        VectorDimensions = EmbeddingValidator.ValidateDimensions(vectorDimensions);
        if (similarity is not (null or "cosine" or "dotProduct" or "euclidean"))
        {
            throw new MongoDBConfigurationException(
                $"{nameof(similarity)} must be cosine, dotProduct, euclidean, or null.");
        }

        Similarity = similarity;
        AutomatedEmbedding = null;
        foreach (string path in filterFieldPaths ?? [])
        {
            FieldPath.Validate(path, nameof(filterFieldPaths));
        }

        FilterFieldPaths = ImmutableCollections.Snapshot(filterFieldPaths);
    }

    /// <summary>
    /// Initializes an automated-embedding Vector Search index definition. Atlas generates embeddings for
    /// <paramref name="textFieldName"/>; the application does not supply dimensions unless
    /// <see cref="MongoDBAutomatedEmbedding.NumDimensions"/> pins them.
    /// </summary>
    /// <param name="indexName">The Vector Search index name.</param>
    /// <param name="textFieldName">The text field Atlas embeds. This is not an embedding-array path.</param>
    /// <param name="automatedEmbedding">The model (and optional dimension pin) named once for this index.</param>
    /// <param name="similarity">
    /// The indexed similarity function, or <see langword="null"/> to omit it and skip similarity comparison.
    /// </param>
    /// <param name="filterFieldPaths">
    /// Field paths that must be independently declared as Vector Search <c>type: "filter"</c> fields.
    /// </param>
    public MongoDBVectorSearchIndexDefinition(
        string indexName,
        string textFieldName,
        MongoDBAutomatedEmbedding automatedEmbedding,
        string? similarity = null,
        IReadOnlyList<string>? filterFieldPaths = null)
    {
        ArgumentNullException.ThrowIfNull(automatedEmbedding);
        IndexName = Internal.IndexName.Validate(indexName, nameof(indexName));
        VectorFieldName = FieldPath.Validate(textFieldName, nameof(textFieldName));
        // 0 means "not pinned". Callers must use IsAutomatedEmbedding / AutomatedEmbedding.NumDimensions rather
        // than treating this as a vector-field dimension count.
        VectorDimensions = automatedEmbedding.NumDimensions ?? 0;
        if (similarity is not (null or "cosine" or "dotProduct" or "euclidean"))
        {
            throw new MongoDBConfigurationException(
                $"{nameof(similarity)} must be cosine, dotProduct, euclidean, or null.");
        }

        Similarity = similarity;
        AutomatedEmbedding = automatedEmbedding;
        foreach (string path in filterFieldPaths ?? [])
        {
            FieldPath.Validate(path, nameof(filterFieldPaths));
        }

        FilterFieldPaths = ImmutableCollections.Snapshot(filterFieldPaths);
    }

    /// <summary>Gets the Vector Search index name.</summary>
    public string IndexName { get; }

    /// <summary>Gets the indexed embedding field path.</summary>
    public string VectorFieldName { get; }

    /// <summary>
    /// Gets the indexed vector dimension count for an application-embedding definition. For an automated-embedding
    /// definition this is <see cref="MongoDBAutomatedEmbedding.NumDimensions"/> when pinned, otherwise <c>0</c>
    /// (the server default). Do not read this without checking <see cref="IsAutomatedEmbedding"/>.
    /// </summary>
    public int VectorDimensions { get; }

    /// <summary>
    /// Gets the automated-embedding selection, or <see langword="null"/> for an application-embedding definition.
    /// </summary>
    public MongoDBAutomatedEmbedding? AutomatedEmbedding { get; }

    /// <summary>Gets whether this definition indexes a text field with Atlas automated embedding.</summary>
    public bool IsAutomatedEmbedding => AutomatedEmbedding is not null;

    /// <summary>
    /// Gets the indexed similarity function, or <see langword="null"/> when similarity is not compared.
    /// </summary>
    public string? Similarity { get; }

    /// <summary>Gets the field paths that must be declared as Vector Search <c>type: "filter"</c> fields.</summary>
    public IReadOnlyList<string> FilterFieldPaths { get; }
}
