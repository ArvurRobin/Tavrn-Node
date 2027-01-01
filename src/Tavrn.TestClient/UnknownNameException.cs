namespace Tavrn.TestClient;

/// <summary>The user has typed something that does not exist. The message says what.</summary>
internal sealed class UnknownNameException(string message) : Exception(message);
