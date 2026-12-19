namespace Chat.Common;

/// <summary>Thrown when the other side breaks the protocol (bad frame, bad JSON, unknown message).</summary>
public sealed class ProtocolException(string message, Exception? innerException = null)
    : Exception(message, innerException);
