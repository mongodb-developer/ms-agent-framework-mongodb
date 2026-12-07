using MongoDB.Bson;

namespace MongoDB.AgentFramework.Internal;

/// <summary>
/// Builds the <c>$vectorSearch</c> body for Atlas automated embedding. The minimum supported driver
/// <c>VectorSearch</c> builder only represents <c>queryVector</c>, so this stage is structured BSON, which the
/// specification allows for an option the driver does not model. The query shape follows the Atlas aggregation
/// reference: <c>query: { text }</c>, mutually exclusive with <c>queryVector</c>.
/// </summary>
internal static class AutomatedEmbeddingQuery
{
    public static BsonDocument StageBody(
        string indexName,
        string textFieldName,
        string queryText,
        string model,
        int limit,
        bool exact,
        int? numCandidates,
        BsonDocument? filter)
    {
        if (exact && numCandidates is not null)
        {
            throw new MongoDBConfigurationException(
                "numCandidates must not be set when exact search is requested.");
        }

        if (string.IsNullOrWhiteSpace(queryText))
        {
            throw new MongoDBConfigurationException("query text must not be empty.");
        }

        if (string.IsNullOrWhiteSpace(model))
        {
            throw new MongoDBConfigurationException("automated embedding model must not be empty.");
        }

        var stage = new BsonDocument
        {
            { "index", indexName },
            { "path", textFieldName },
            { "query", new BsonDocument("text", queryText) },
            { "model", model },
            { "limit", limit },
        };
        if (exact)
        {
            stage.Add("exact", true);
        }
        else if (numCandidates is int candidates)
        {
            stage.Add("numCandidates", candidates);
        }

        if (filter is not null)
        {
            stage.Add("filter", filter);
        }

        return stage;
    }
}
