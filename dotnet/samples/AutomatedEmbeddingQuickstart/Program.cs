using Microsoft.Extensions.AI;
using MongoDB.AgentFramework;
using MongoDB.Bson;
using MongoDB.Driver;

if (args.Length == 1 && string.Equals(args[0], "--validate-only", StringComparison.Ordinal))
{
    _ = new MongoDBAutomatedEmbedding(ModelName());
    Console.WriteLine(
        "Automated embedding configuration is valid. Local development uses " +
        "mongodb/mongodb-atlas-local:preview with VOYAGE_API_KEY set on the container, not in this process.");
    return;
}

if (args.Length != 0)
{
    throw new ArgumentException("Usage: dotnet run --project ... -- [--validate-only]");
}

string uri = Environment.GetEnvironmentVariable("MONGODB_URI")
    ?? throw new InvalidOperationException("Set MONGODB_URI.");
string databaseName = Environment.GetEnvironmentVariable("MONGODB_DATABASE")
    ?? throw new InvalidOperationException("Set MONGODB_DATABASE.");
string memoryCollectionName = Environment.GetEnvironmentVariable("MONGODB_MEMORY_COLLECTION")
    ?? "agent_framework_auto_memories";
string ragCollectionName = Environment.GetEnvironmentVariable("MONGODB_RAG_COLLECTION")
    ?? "agent_framework_auto_knowledge";
var automated = new MongoDBAutomatedEmbedding(ModelName());

using var client = new MongoClient(uri);
IMongoDatabase database = client.GetDatabase(databaseName);

await RunMemoryAsync(database, memoryCollectionName, automated);
await RunRagAsync(database, ragCollectionName, automated);

static async Task RunMemoryAsync(
    IMongoDatabase database,
    string collectionName,
    MongoDBAutomatedEmbedding automated)
{
    await using var memory = new MongoDBMemoryProvider(
        database,
        collectionName,
        automated,
        _ => new MongoDBMemoryProvider.State(
            new MongoDBMemoryScope(applicationId: "quickstart", userId: "user-123")));
    var storageScope = new MongoDBMemoryScope(
        applicationId: "quickstart",
        userId: "user-123",
        sessionId: "session-1");
    var retrievalScope = new MongoDBMemoryScope(applicationId: "quickstart", userId: "user-123");

    await memory.StoreAsync(
        [new ChatMessage(ChatRole.User, "I prefer aisle seats.")],
        storageScope);
    await memory.EnsureVectorSearchIndexAsync(waitUntilReady: true, timeout: TimeSpan.FromMinutes(2));
    IReadOnlyList<MongoDBMemorySearchResult> results = await PollMemoryAsync(memory, retrievalScope);
    Console.WriteLine($"Memory: {results[0].Message.Text}");
}

static async Task RunRagAsync(
    IMongoDatabase database,
    string collectionName,
    MongoDBAutomatedEmbedding automated)
{
    IMongoCollection<BsonDocument> chunks = database.GetCollection<BsonDocument>(collectionName);
    await chunks.DeleteManyAsync(Builders<BsonDocument>.Filter.Eq("source.name", "auto-embed-quickstart"));
    await chunks.InsertManyAsync(
    [
        new BsonDocument
        {
            { "text", "Aisle seats leave more room for long legs." },
            { "source", new BsonDocument("name", "auto-embed-quickstart") },
        },
        new BsonDocument
        {
            { "text", "Window seats are better for sleeping on overnight flights." },
            { "source", new BsonDocument("name", "auto-embed-quickstart") },
        },
    ]);

    var vectorDefinition = new MongoDBVectorSearchIndexDefinition(
        "agent_framework_rag_vector",
        "text",
        automated);
    var searchDefinition = new MongoDBSearchIndexDefinition(
        "agent_framework_rag_search",
        ["text"]);
    await using var indexes = new MongoDBRAGIndexManager(
        database,
        collectionName,
        vectorDefinition,
        searchDefinition);
    await indexes.EnsureVectorSearchIndexAsync(waitUntilReady: true, timeout: TimeSpan.FromMinutes(3));
    await indexes.EnsureSearchIndexAsync(waitUntilReady: true, timeout: TimeSpan.FromMinutes(3));

    var options = new MongoDBRAGProviderOptions { SearchMode = MongoDBSearchMode.HybridRrf, TopK = 2 };
    await using var rag = new MongoDBRAGProvider(database, collectionName, automated, options);
    IReadOnlyList<MongoDBRAGResult> results = await PollRagAsync(rag);
    Console.WriteLine($"RAG: {results[0].Text}");
}

static async Task<IReadOnlyList<MongoDBMemorySearchResult>> PollMemoryAsync(
    MongoDBMemoryProvider memory,
    MongoDBMemoryScope scope)
{
    using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(2));
    while (true)
    {
        IReadOnlyList<MongoDBMemorySearchResult> results = await memory.SearchAsync(
            "seat preference",
            scope,
            exact: true,
            cancellationToken: cts.Token);
        if (results.Count > 0)
        {
            return results;
        }

        await Task.Delay(TimeSpan.FromSeconds(2), cts.Token);
    }
}

static async Task<IReadOnlyList<MongoDBRAGResult>> PollRagAsync(MongoDBRAGProvider rag)
{
    using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(2));
    while (true)
    {
        IReadOnlyList<MongoDBRAGResult> results = await rag.SearchAsync(
            "where should a tall passenger sit",
            cts.Token);
        if (results.Count > 0)
        {
            return results;
        }

        await Task.Delay(TimeSpan.FromSeconds(2), cts.Token);
    }
}

static string ModelName() =>
    Environment.GetEnvironmentVariable("MONGODB_AUTOMATED_EMBEDDING_MODEL")
    ?? MongoDBAutomatedEmbedding.RecommendedModel;
