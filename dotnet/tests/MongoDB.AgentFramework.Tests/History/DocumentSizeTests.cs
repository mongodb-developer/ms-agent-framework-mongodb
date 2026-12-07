using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using MongoDB.Bson;
using System.Runtime.CompilerServices;
using System.Text.Json;

#pragma warning disable MAAI001

namespace MongoDB.AgentFramework.Tests.History;

public sealed class DocumentSizeTests
{
    [Fact]
    public async Task SaveAcceptsADocumentAtTheLimitAndRejectsOneByteOver()
    {
        ChatMessage fitting = new(ChatRole.User, "boundary") { MessageId = "fit-1" };
        var measured = new HistoryCollectionState();
        var measuring = Create(measured, maxBytes: null);
        await measuring.SaveMessagesAsync("session", [fitting]);
        int size = measured.Documents.Single(document => document["_kind"] == "message").ToBson().Length;

        var atLimit = new HistoryCollectionState();
        await Create(atLimit, size).SaveMessagesAsync(
            "session",
            [new ChatMessage(ChatRole.User, "boundary") { MessageId = "fit-2" }]);
        Assert.Contains(atLimit.Documents, document => document["_kind"] == "message");
        Assert.DoesNotContain(atLimit.Documents, document => document["_kind"] == "reservation");

        var over = new HistoryCollectionState();
        MongoDBPersistenceException exception = await Assert.ThrowsAsync<MongoDBPersistenceException>(() =>
            Create(over, size - 1).SaveMessagesAsync(
                "session",
                [new ChatMessage(ChatRole.User, "boundary") { MessageId = "fit-3" }]));

        Assert.Contains("was not written", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(over.Documents, document => document["_kind"] == "message");
        Assert.DoesNotContain(over.Documents, document => document["_kind"] == "reservation");
    }

    [Fact]
    public async Task OversizedAttachmentIsRejectedBeforeTheModelCallAndLeavesNoReservation()
    {
        var state = new HistoryCollectionState();
        var provider = Create(state, maxBytes: 512);
        var message = new ChatMessage(
            ChatRole.User,
            [new DataContent(new byte[2048], "application/octet-stream")])
        {
            MessageId = "attachment",
        };

        MongoDBPersistenceException exception = await Assert.ThrowsAsync<MongoDBPersistenceException>(() =>
            provider.InvokingAsync(
                new ChatHistoryProvider.InvokingContext(new StubAgent(), null, [message])).AsTask());

        Assert.IsNotType<FormatException>(exception);
        Assert.Empty(state.InsertAttempts);
        Assert.DoesNotContain(state.Documents, document => document["_kind"] == "reservation");
    }

    [Fact]
    public void InvalidMaxDocumentBytesIsRejectedAtConstruction()
    {
        Assert.Throws<MongoDBConfigurationException>(() => Create(new HistoryCollectionState(), 0));
        Assert.Throws<MongoDBConfigurationException>(() =>
            Create(new HistoryCollectionState(), (16 * 1024 * 1024) + 1));
    }

    private static MongoDBChatHistoryProvider Create(HistoryCollectionState state, int? maxBytes) =>
        new(
            HistoryCollectionProxy.Create(state),
            new MongoDBChatHistoryProviderOptions
            {
                ApplicationId = "app",
                AgentId = "agent",
                SessionId = "session",
                MaxDocumentBytes = maxBytes,
            });

    private sealed class StubAgent : AIAgent
    {
        protected override ValueTask<AgentSession> CreateSessionCoreAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        protected override ValueTask<JsonElement> SerializeSessionCoreAsync(
            AgentSession session,
            JsonSerializerOptions? jsonSerializerOptions,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        protected override ValueTask<AgentSession> DeserializeSessionCoreAsync(
            JsonElement serializedSession,
            JsonSerializerOptions? jsonSerializerOptions,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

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
