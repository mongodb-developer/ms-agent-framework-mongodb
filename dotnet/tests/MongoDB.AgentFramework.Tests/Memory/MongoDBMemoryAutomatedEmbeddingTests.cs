using Microsoft.Extensions.AI;
using MongoDB.Bson;

namespace MongoDB.AgentFramework.Tests.Memory;

public sealed class MongoDBMemoryAutomatedEmbeddingTests
{
    [Fact]
    public async Task StoreWritesTextAndDoesNotWriteAnEmbeddingField()
    {
        var state = new MemoryCollectionState();
        var scope = new MongoDBMemoryScope(applicationId: "app", userId: "user");
        var provider = new MongoDBMemoryProvider(
            MemoryCollectionProxy.Create(state),
            new MongoDBAutomatedEmbedding(MongoDBAutomatedEmbedding.RecommendedModel),
            _ => new MongoDBMemoryProvider.State(scope));

        int stored = await provider.StoreAsync(
            [new ChatMessage(ChatRole.User, "I prefer blue.")],
            scope);

        Assert.Equal(1, stored);
        Assert.True(provider.UsesAutomatedEmbedding);
        BsonDocument document = Assert.Single(state.Inserted);
        Assert.Equal("I prefer blue.", document["content"].AsString);
        Assert.False(document.Contains("content_embedding"));
    }

    [Fact]
    public async Task SearchSendsQueryTextAndNotAQueryVector()
    {
        var state = new MemoryCollectionState
        {
            SearchIndexes =
            [
                new BsonDocument
                {
                    { "name", "agent_framework_memory" },
                    { "type", "vectorSearch" },
                    { "status", "READY" },
                    { "queryable", true },
                    { "latestDefinition", new BsonDocument("fields", new BsonArray
                    {
                        new BsonDocument
                        {
                            { "type", "autoEmbed" },
                            { "modality", "text" },
                            { "path", "content" },
                            { "model", "voyage-4-lite" },
                        },
                    }) },
                },
            ],
        };
        var scope = new MongoDBMemoryScope(applicationId: "app", userId: "user");
        var provider = new MongoDBMemoryProvider(
            MemoryCollectionProxy.Create(state),
            new MongoDBAutomatedEmbedding("voyage-4-lite", numDimensions: 512),
            _ => new MongoDBMemoryProvider.State(scope));

        await provider.SearchAsync("blue preference", scope);

        BsonDocument vectorSearch = state.AggregateStages[0]["$vectorSearch"].AsBsonDocument;
        Assert.Equal("content", vectorSearch["path"].AsString);
        Assert.Equal("blue preference", vectorSearch["query"]["text"].AsString);
        Assert.Equal("voyage-4-lite", vectorSearch["model"].AsString);
        Assert.False(vectorSearch.Contains("queryVector"));
        Assert.Equal(scope.ToFields()["application_id"], vectorSearch["filter"]["application_id"].AsString);
    }

    [Fact]
    public async Task EnsureCreatesAnAutoEmbedIndexOnTheContentField()
    {
        var state = new MemoryCollectionState();
        var scope = new MongoDBMemoryScope(applicationId: "app");
        var provider = new MongoDBMemoryProvider(
            MemoryCollectionProxy.Create(state),
            new MongoDBAutomatedEmbedding("voyage-4"),
            _ => new MongoDBMemoryProvider.State(scope));

        await provider.EnsureVectorSearchIndexAsync();

        BsonDocument field = state.CreatedSearchIndex!.Definition["fields"].AsBsonArray[0].AsBsonDocument;
        Assert.Equal("autoEmbed", field["type"].AsString);
        Assert.Equal("text", field["modality"].AsString);
        Assert.Equal("content", field["path"].AsString);
        Assert.Equal("voyage-4", field["model"].AsString);
        Assert.Equal("cosine", field["similarity"].AsString);
        Assert.False(field.Contains("numDimensions"));
    }

    [Fact]
    public void RejectsAnUnsupportedModel()
    {
        Assert.Throws<MongoDBConfigurationException>(() => new MongoDBAutomatedEmbedding("text-embedding-3-small"));
    }

    [Fact]
    public async Task ApplicationEmbeddingValidationRejectsAnAutoEmbedIndex()
    {
        var state = new MemoryCollectionState
        {
            SearchIndexes =
            [
                new BsonDocument
                {
                    { "name", "facade_vector" },
                    { "type", "vectorSearch" },
                    { "status", "READY" },
                    { "queryable", true },
                    { "latestDefinition", new BsonDocument("fields", new BsonArray
                    {
                        new BsonDocument
                        {
                            { "type", "autoEmbed" },
                            { "modality", "text" },
                            { "path", "embedding" },
                            { "model", "voyage-4" },
                        },
                    }) },
                },
            ],
        };
        var manager = new MongoDBMemoryIndexManager(
            MemoryCollectionProxy.Create(state),
            new MongoDBVectorSearchIndexDefinition("facade_vector", "embedding", 3));

        MongoDBIndexMismatchException exception = await Assert.ThrowsAsync<MongoDBIndexMismatchException>(
            () => manager.ValidateIndexAsync());
        Assert.Contains("type 'vector'", exception.Message);
    }
}
