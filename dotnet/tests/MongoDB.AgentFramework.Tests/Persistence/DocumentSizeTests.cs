using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using MongoDB.Bson;
using System.Runtime.CompilerServices;
using System.Text.Json;

#pragma warning disable MAAI001

namespace MongoDB.AgentFramework.Tests.Persistence;

public sealed class DocumentSizeTests
{
    [Fact]
    public async Task SessionStoreAcceptsASnapshotAtTheLimitAndRejectsOneByteOver()
    {
        var agent = new FakeSessionAgent();
        var measuredState = new SessionCollectionState();
        var measured = CreateSession(measuredState, maxBytes: null);
        MongoDBAgentSessionRecord created = await measured.CreateAsync("session-fit", new TestSession(), agent);
        int size = measuredState.Documents.Single().ToBson().Length;

        var atLimit = new SessionCollectionState();
        await CreateSession(atLimit, size).CreateAsync("session-at", new TestSession(), agent);
        Assert.Single(atLimit.Documents);

        var over = new SessionCollectionState();
        MongoDBPersistenceException exception = await Assert.ThrowsAsync<MongoDBPersistenceException>(() =>
            CreateSession(over, size - 1).CreateAsync("session-over", new TestSession(), agent));
        Assert.Contains("was not written", exception.Message, StringComparison.Ordinal);
        Assert.Empty(over.Documents);
        Assert.Equal("1", created.Version);
    }

    [Fact]
    public async Task CheckpointStoreRejectsAnOversizedPayloadBeforeOpeningATransaction()
    {
        var state = new CheckpointCollectionState();
        var store = CreateCheckpoint(state, maxBytes: 256);
        JsonElement payload = JsonSerializer.SerializeToElement(new string('x', 4096));

        MongoDBPersistenceException exception = await Assert.ThrowsAsync<MongoDBPersistenceException>(() =>
            store.SaveCheckpointAsync("session", "checkpoint", payload));

        Assert.Contains("was not written", exception.Message, StringComparison.Ordinal);
        Assert.Empty(state.Documents);
    }

    [Fact]
    public async Task CheckpointStoreAcceptsAPayloadAtTheMeasuredLimit()
    {
        var agentPayload = JsonSerializer.SerializeToElement("ok");
        var measuredState = new CheckpointCollectionState();
        await CreateCheckpoint(measuredState, maxBytes: null).SaveCheckpointAsync(
            "session",
            "checkpoint-fit",
            agentPayload);
        int size = measuredState.Documents.Single(document => document["doc_type"] == "checkpoint").ToBson().Length;

        var atLimit = new CheckpointCollectionState();
        await CreateCheckpoint(atLimit, size).SaveCheckpointAsync("session", "checkpoint-at", agentPayload);
        Assert.Contains(
            atLimit.Documents,
            document => document.TryGetValue("checkpoint_id", out BsonValue id) && id == "checkpoint-at");
    }

    private static MongoDBAgentSessionStore CreateSession(SessionCollectionState state, int? maxBytes) =>
        new(
            SessionCollectionProxy.Create(state),
            new MongoDBAgentSessionStoreOptions
            {
                ApplicationId = "app",
                AgentId = "agent",
                MaxDocumentBytes = maxBytes,
            });

    private static MongoDBCheckpointStore CreateCheckpoint(CheckpointCollectionState state, int? maxBytes) =>
        new(
            CheckpointCollectionProxy.Create(state),
            new MongoDBCheckpointStoreOptions
            {
                WorkflowId = "workflow",
                ContinuationTokenSigningKey = CheckpointStoreTestSigningKey.Bytes,
                MaxDocumentBytes = maxBytes,
            });

    private sealed class TestSession : AgentSession
    {
        public TestSession()
        {
        }

        public TestSession(AgentSessionStateBag stateBag)
            : base(stateBag)
        {
        }
    }

    private sealed class FakeSessionAgent : AIAgent
    {
        protected override ValueTask<AgentSession> CreateSessionCoreAsync(CancellationToken cancellationToken) =>
            ValueTask.FromResult<AgentSession>(new TestSession());

        protected override ValueTask<JsonElement> SerializeSessionCoreAsync(
            AgentSession session,
            JsonSerializerOptions? jsonSerializerOptions,
            CancellationToken cancellationToken) =>
            ValueTask.FromResult(session.StateBag.Serialize());

        protected override ValueTask<AgentSession> DeserializeSessionCoreAsync(
            JsonElement serializedSession,
            JsonSerializerOptions? jsonSerializerOptions,
            CancellationToken cancellationToken) =>
            ValueTask.FromResult<AgentSession>(new TestSession(AgentSessionStateBag.Deserialize(serializedSession)));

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
}
