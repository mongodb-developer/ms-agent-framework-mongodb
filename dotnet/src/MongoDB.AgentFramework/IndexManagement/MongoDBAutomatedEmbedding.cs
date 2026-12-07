namespace MongoDB.AgentFramework;

/// <summary>
/// Names the Atlas Voyage AI model that generates embeddings for one text field. Atlas creates and maintains the
/// vectors; the application stores text and searches with text, so no <c>IEmbeddingGenerator</c> and no caller-supplied
/// dimension count are required.
/// </summary>
/// <remarks>
/// Automated embedding is generally available on MongoDB Atlas. On Atlas Local and other self-managed deployments it
/// is a preview feature and requires the <c>mongodb/mongodb-atlas-local:preview</c> image (or an equivalent
/// <c>mongot</c> build) plus a Voyage AI key on the server, not on this client. <c>voyage-code-4</c> is Atlas-only;
/// self-managed deployments use <c>voyage-code-3</c> for code.
/// </remarks>
public sealed class MongoDBAutomatedEmbedding
{
    /// <summary>The recommended general-purpose model (<c>voyage-4</c>).</summary>
    public const string RecommendedModel = "voyage-4";

    /// <summary>The only supported data modality. Automated embedding is text-only.</summary>
    public const string Modality = "text";

    private static readonly HashSet<string> ModelNames = new(StringComparer.Ordinal)
    {
        "voyage-4",
        "voyage-4-lite",
        "voyage-4-large",
        "voyage-code-4",
        "voyage-code-3",
    };

    private static readonly HashSet<int> DimensionNames = [256, 512, 1024, 2048];

    /// <summary>Gets the Atlas-supported model names this package accepts.</summary>
    public static IReadOnlySet<string> SupportedModels { get; } = ModelNames;

    /// <summary>
    /// Gets the optional dimension counts Atlas accepts when a caller pins <see cref="NumDimensions"/>. Omitting
    /// the count leaves the server default (1024) in place.
    /// </summary>
    public static IReadOnlySet<int> SupportedDimensions { get; } = DimensionNames;

    /// <summary>Creates an automated-embedding selection.</summary>
    /// <param name="model">An Atlas-supported Voyage AI model name. See <see cref="SupportedModels"/>.</param>
    /// <param name="numDimensions">
    /// Optional pinned dimension count (<c>256</c>, <c>512</c>, <c>1024</c>, or <c>2048</c>). <see langword="null"/>
    /// omits <c>numDimensions</c> from the index so Atlas uses its default.
    /// </param>
    /// <exception cref="MongoDBConfigurationException">
    /// <paramref name="model"/> is not an Atlas-supported automated-embedding model, or
    /// <paramref name="numDimensions"/> is not one of the supported counts.
    /// </exception>
    public MongoDBAutomatedEmbedding(string model, int? numDimensions = null)
    {
        if (string.IsNullOrWhiteSpace(model) || !ModelNames.Contains(model))
        {
            throw new MongoDBConfigurationException(
                $"{nameof(model)} must be an Atlas automated-embedding model: " +
                $"{string.Join(", ", ModelNames.Order(StringComparer.Ordinal))}.");
        }

        if (numDimensions is int dimensions && !DimensionNames.Contains(dimensions))
        {
            throw new MongoDBConfigurationException(
                $"{nameof(numDimensions)} must be omitted or one of 256, 512, 1024, or 2048.");
        }

        Model = model;
        NumDimensions = numDimensions;
    }

    /// <summary>Gets the Voyage AI model Atlas uses at index time and, when this package builds the query, at query time.</summary>
    public string Model { get; }

    /// <summary>Gets the pinned dimension count, or <see langword="null"/> when the server default is used.</summary>
    public int? NumDimensions { get; }
}
