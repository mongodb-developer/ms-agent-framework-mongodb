using MongoDB.AgentFramework.Internal;
using MongoDB.Bson;

namespace MongoDB.AgentFramework.Tests.RAG;

public sealed class MongoDBRAGAutomatedEmbeddingTests
{
    [Fact]
    public async Task VectorSearchSendsQueryTextOnTheChunkField()
    {
        var state = new RAGCollectionState
        {
            SearchIndexes =
            [
                new BsonDocument
                {
                    { "name", "agent_framework_rag_vector" },
                    { "type", "vectorSearch" },
                    { "status", "READY" },
                    { "queryable", true },
                    { "latestDefinition", new BsonDocument("fields", new BsonArray
                    {
                        new BsonDocument
                        {
                            { "type", "autoEmbed" },
                            { "modality", "text" },
                            { "path", "text" },
                            { "model", "voyage-4" },
                        },
                    }) },
                },
            ],
        };
        var provider = new MongoDBRAGProvider(
            RAGCollectionProxy.Create(state),
            new MongoDBAutomatedEmbedding("voyage-4"),
            new MongoDBRAGProviderOptions
            {
                SearchMode = MongoDBSearchMode.VectorAnn,
                MandatoryFilter = MongoDBRAGFilter.Equal("tenant_id", "tenant-a"),
            });

        await provider.SearchAsync("blue widgets");

        BsonDocument vectorSearch = state.AggregateStages[0]["$vectorSearch"].AsBsonDocument;
        Assert.Equal("text", vectorSearch["path"].AsString);
        Assert.Equal("blue widgets", vectorSearch["query"]["text"].AsString);
        Assert.Equal("voyage-4", vectorSearch["model"].AsString);
        Assert.False(vectorSearch.Contains("queryVector"));
        Assert.True(vectorSearch.Contains("filter"));
        Assert.True(provider.UsesAutomatedEmbedding);
    }

    [Fact]
    public async Task HybridRankFusionSendsQueryTextOnTheVectorInput()
    {
        var state = new RAGCollectionState
        {
            Results = [new BsonDocument { { "_id", "chunk-1" }, { "text", "chunk" }, { "_ragScore", 0.5 } }],
            SearchIndexes =
            [
                new BsonDocument
                {
                    { "name", "agent_framework_rag_vector" },
                    { "type", "vectorSearch" },
                    { "status", "READY" },
                    { "queryable", true },
                    { "latestDefinition", new BsonDocument("fields", new BsonArray
                    {
                        new BsonDocument
                        {
                            { "type", "autoEmbed" },
                            { "modality", "text" },
                            { "path", "text" },
                            { "model", "voyage-4" },
                        },
                    }) },
                },
                RAGIndexFixtures.ValidSearchIndex(),
            ],
        };
        var provider = new MongoDBRAGProvider(
            RAGCollectionProxy.Create(state),
            new MongoDBAutomatedEmbedding("voyage-4"),
            new MongoDBRAGProviderOptions { SearchMode = MongoDBSearchMode.HybridRrf });

        await provider.SearchAsync("blue widgets");

        BsonDocument vectorSearch = state.AggregateStages[0]["$rankFusion"]["input"]["pipelines"]["vector"]
            .AsBsonArray[0]["$vectorSearch"].AsBsonDocument;
        Assert.Equal("text", vectorSearch["path"].AsString);
        Assert.Equal("blue widgets", vectorSearch["query"]["text"].AsString);
        Assert.False(vectorSearch.Contains("queryVector"));
        Assert.False(vectorSearch.Contains("exact"));
    }

    [Fact]
    public void FullTextModeRejectsTheAutomatedConstructor()
    {
        Assert.Throws<MongoDBConfigurationException>(() => new MongoDBRAGProvider(
            RAGCollectionProxy.Create(new RAGCollectionState()),
            new MongoDBAutomatedEmbedding("voyage-4"),
            new MongoDBRAGProviderOptions { SearchMode = MongoDBSearchMode.FullText }));
    }

    [Fact]
    public void PipelineBuilderOmitsQueryVector()
    {
        BsonDocument[] stages = RAGPipelineBuilder.BuildHybridRankFusionPipeline(
            vectorIndexName: "vector_index",
            textFieldName: "text",
            queryText: "blue widgets",
            embeddingModel: "voyage-4",
            vectorNumCandidates: 50,
            vectorCandidateLimit: 20,
            vectorFilter: null,
            searchIndexName: "search_index",
            textFieldNames: ["text"],
            textCandidateLimit: 20,
            searchFilter: null,
            vectorWeight: 1,
            textWeight: 1,
            includeScoreDetails: false,
            limit: 5);

        BsonDocument vectorSearch = stages[0]["$rankFusion"]["input"]["pipelines"]["vector"]
            .AsBsonArray[0]["$vectorSearch"].AsBsonDocument;
        Assert.Equal("blue widgets", vectorSearch["query"]["text"].AsString);
        Assert.False(vectorSearch.Contains("queryVector"));
    }

    [Fact]
    public async Task IndexManagerCreatesAndValidatesAnAutoEmbedIndex()
    {
        var definition = new MongoDBVectorSearchIndexDefinition(
            "knowledge_vector",
            "text",
            new MongoDBAutomatedEmbedding("voyage-4", numDimensions: 1024),
            similarity: "cosine",
            filterFieldPaths: ["tenant_id"]);
        var state = new RAGCollectionState();
        var manager = new MongoDBRAGIndexManager(RAGCollectionProxy.Create(state), definition, searchDefinition: null);

        await manager.EnsureVectorSearchIndexAsync();

        BsonDocument created = state.CreatedSearchIndex!.Definition["fields"].AsBsonArray[0].AsBsonDocument;
        Assert.Equal("autoEmbed", created["type"].AsString);
        Assert.Equal("voyage-4", created["model"].AsString);
        Assert.Equal(1024, created["numDimensions"].AsInt32);
        Assert.Equal("tenant_id", state.CreatedSearchIndex.Definition["fields"].AsBsonArray[1]["path"].AsString);

        state.SearchIndexes =
        [
            new BsonDocument
            {
                { "name", "knowledge_vector" },
                { "type", "vectorSearch" },
                { "status", "READY" },
                { "queryable", true },
                { "latestDefinition", state.CreatedSearchIndex.Definition },
            },
        ];
        MongoDBIndexComparison comparison = await manager.ValidateVectorSearchIndexAsync();
        Assert.True(comparison.IsCompatible);

        state.SearchIndexes[0]["latestDefinition"]["fields"].AsBsonArray[0]["model"] = "voyage-4-lite";
        await Assert.ThrowsAsync<MongoDBIndexMismatchException>(() => manager.ValidateVectorSearchIndexAsync());
    }
}
