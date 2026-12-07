using MongoDB.Bson;

namespace MongoDB.AgentFramework.Internal;

/// <summary>
/// Guards persisted documents against MongoDB's BSON document limit using the serialized size,
/// including encoding overhead, rather than a raw payload estimate.
/// </summary>
internal static class BsonDocumentLimits
{
    /// <summary>MongoDB's maximum BSON document size, in bytes. A larger document is rejected by the server.</summary>
    public const int MongoDbMaxDocumentBytes = 16 * 1024 * 1024;

    public static int Resolve(int? configured, string optionName)
    {
        if (configured is null)
        {
            return MongoDbMaxDocumentBytes;
        }

        if (configured is < 1 or > MongoDbMaxDocumentBytes)
        {
            throw new MongoDBConfigurationException(
                $"{optionName} must be between 1 and {MongoDbMaxDocumentBytes} bytes.");
        }

        return configured.Value;
    }

    public static void EnsureFits(BsonDocument document, int maxBytes, string operation)
    {
        ArgumentNullException.ThrowIfNull(document);
        int size;
        try
        {
            size = document.ToBson().Length;
        }
        catch (FormatException exception)
        {
            throw Oversized(operation, measuredBytes: null, maxBytes, exception);
        }

        if (size > maxBytes)
        {
            throw Oversized(operation, size, maxBytes, inner: null);
        }
    }

    public static MongoDBPersistenceException Oversized(
        string operation,
        int? measuredBytes,
        int maxBytes,
        Exception? inner)
    {
        string measured = measuredBytes is { } bytes
            ? $" Serialized size is {bytes} bytes."
            : " The driver rejected the document while measuring its serialized size.";
        string message =
            $"{operation} exceeds the configured BSON document limit of {maxBytes} bytes and was not written. " +
            "Attachment and payload bytes are not stripped or offloaded." + measured +
            " Reduce the payload or raise MaxDocumentBytes up to MongoDB's 16 MiB limit.";
        return inner is null
            ? new MongoDBPersistenceException(message)
            : new MongoDBPersistenceException(message, inner);
    }
}
