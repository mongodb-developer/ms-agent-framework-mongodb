using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using MongoDB.Bson;
using MongoDB.Driver;
using MongoDB.Driver.Core.Events;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;

#pragma warning disable MAAI001

namespace MongoDB.AgentFramework.Tests.Persistence;

public sealed class IndexQueryExplainTests
{
    [MongoIndexExplainFact]
    [Trait("Category", "integration-persistence")]
    public async Task HistoryCheckpointAndSessionQueriesUseAnIndex()
    {
        string uri = Environment.GetEnvironmentVariable("MONGODB_URI")!;
        string databaseName = Environment.GetEnvironmentVariable("MONGODB_DATABASE")!;
        string suffix = Guid.NewGuid().ToString("N");
        var commands = new List<BsonDocument>();
        var settings = MongoClientSettings.FromConnectionString(uri);
        settings.ClusterConfigurator = builder =>
            builder.Subscribe<CommandStartedEvent>(started =>
            {
                if (started.CommandName is "find" or "delete" or "update" or "findAndModify")
                {
                    lock (commands)
                    {
                        commands.Add(started.Command.DeepClone().AsBsonDocument);
                    }
                }
            });
        using var client = new MongoClient(settings);
        IMongoDatabase database = client.GetDatabase(databaseName);
        string historyName = $"af_explain_history_{suffix}";
        string checkpointName = $"af_explain_checkpoint_{suffix}";
        string sessionName = $"af_explain_session_{suffix}";
        try
        {
            await ExerciseHistoryAsync(database.GetCollection<BsonDocument>(historyName));
            await ExerciseCheckpointAsync(database.GetCollection<BsonDocument>(checkpointName));
            await ExerciseSessionAsync(database.GetCollection<BsonDocument>(sessionName));

            BsonDocument[] captured;
            lock (commands)
            {
                captured = commands.ToArray();
            }

            Assert.NotEmpty(captured);
            foreach (BsonDocument capturedCommand in captured)
            {
                if (IsReservationCleanup(capturedCommand) ||
                    !Targets(capturedCommand, historyName, checkpointName, sessionName))
                {
                    continue;
                }

                BsonDocument command = BsonDocument.Parse(capturedCommand.ToJson());
                command.Remove("$db");
                command.Remove("lsid");
                command.Remove("$clusterTime");
                command.Remove("$readPreference");
                BsonDocument explained = await database.RunCommandAsync<BsonDocument>(
                    new BsonDocument
                    {
                        { "explain", command },
                        { "verbosity", "queryPlanner" },
                    });
                string plan = explained.ToJson();
                Assert.DoesNotContain("COLLSCAN", plan);
                Assert.Contains("IXSCAN", plan);
            }
        }
        finally
        {
            await database.DropCollectionAsync(historyName);
            await database.DropCollectionAsync(checkpointName);
            await database.DropCollectionAsync(sessionName);
        }
    }

    private static async Task ExerciseHistoryAsync(IMongoCollection<BsonDocument> collection)
    {
        var provider = new MongoDBChatHistoryProvider(
            collection,
            new MongoDBChatHistoryProviderOptions
            {
                ApplicationId = "explain-app",
                AgentId = "explain-agent",
                SessionId = "explain-session",
                Retention = TimeSpan.FromDays(1),
            });
        await provider.EnsureIndexesAsync();
        await provider.SaveMessagesAsync(
            "explain-session",
            [new ChatMessage(ChatRole.User, "hello") { MessageId = "m-1" }]);
        await provider.GetMessagesAsync("explain-session");
        await provider.ClearMessagesAsync("explain-session");
        await provider.DisposeAsync();
    }

    private static async Task ExerciseCheckpointAsync(IMongoCollection<BsonDocument> collection)
    {
        var store = new MongoDBCheckpointStore(
            collection,
            new MongoDBCheckpointStoreOptions
            {
                WorkflowId = "explain-workflow",
                ContinuationTokenSigningKey = RandomNumberGenerator.GetBytes(32),
            });
        await store.EnsureIndexesAsync();
        // Reads issue the lookup queries even when no checkpoint exists. Save uses a transaction, which a
        // standalone server cannot run; the query plan does not depend on a stored document.
        await store.GetLatestCheckpointAsync("run-1");
        await store.ListCheckpointsAsync("run-1", 10);
        await store.LoadCheckpointAsync("run-1", "checkpoint-1");
        await store.DisposeAsync();
    }

    private static async Task ExerciseSessionAsync(IMongoCollection<BsonDocument> collection)
    {
        var store = new MongoDBAgentSessionStore(
            collection,
            new MongoDBAgentSessionStoreOptions
            {
                ApplicationId = "explain-app",
                AgentId = "explain-agent",
            });
        var agent = new ExplainAgent();
        AgentSession session = await agent.CreateSessionAsync();
        await store.EnsureIndexesAsync();
        await store.CreateAsync("explain-session", session, agent);
        await store.GetAsync("explain-session", agent);
        await store.ListAsync(10);
        await store.DisposeAsync();
    }

    private static bool Targets(BsonDocument command, params string[] collections)
    {
        foreach (BsonElement element in command.Elements)
        {
            if (element.Value.IsString && collections.Contains(element.Value.AsString, StringComparer.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsReservationCleanup(BsonDocument command)
    {
        if (!command.TryGetValue("deletes", out BsonValue deletes) || !deletes.IsBsonArray)
        {
            return false;
        }

        return deletes.AsBsonArray.Any(static delete =>
            delete.IsBsonDocument &&
            delete.AsBsonDocument.GetValue("q", new BsonDocument()).ToString()!.Contains(
                "reservation",
                StringComparison.Ordinal));
    }

    private sealed class ExplainSession : AgentSession
    {
        public ExplainSession()
        {
        }

        public ExplainSession(AgentSessionStateBag stateBag)
            : base(stateBag)
        {
        }
    }

    private sealed class ExplainAgent : AIAgent
    {
        protected override ValueTask<AgentSession> CreateSessionCoreAsync(
            CancellationToken cancellationToken) =>
            ValueTask.FromResult<AgentSession>(new ExplainSession());

        protected override ValueTask<JsonElement> SerializeSessionCoreAsync(
            AgentSession session,
            JsonSerializerOptions? jsonSerializerOptions,
            CancellationToken cancellationToken) =>
            ValueTask.FromResult(session.StateBag.Serialize());

        protected override ValueTask<AgentSession> DeserializeSessionCoreAsync(
            JsonElement serializedSession,
            JsonSerializerOptions? jsonSerializerOptions,
            CancellationToken cancellationToken) =>
            ValueTask.FromResult<AgentSession>(
                new ExplainSession(AgentSessionStateBag.Deserialize(serializedSession)));

        protected override Task<AgentResponse> RunCoreAsync(
            IEnumerable<ChatMessage> messages,
            AgentSession? session,
            AgentRunOptions? options,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        protected override async IAsyncEnumerable<AgentResponseUpdate> RunCoreStreamingAsync(
            IEnumerable<ChatMessage> messages,
            AgentSession? session,
            AgentRunOptions? options,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.CompletedTask;
            yield break;
        }
    }

    private sealed class MongoIndexExplainFactAttribute : FactAttribute
    {
        public MongoIndexExplainFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("MONGODB_URI")) ||
                string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("MONGODB_DATABASE")))
            {
                Skip = "MONGODB_URI and MONGODB_DATABASE are required for index explain coverage.";
            }
        }
    }
}
