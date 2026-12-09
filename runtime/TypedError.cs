using System;

public sealed class TypedError(string message) : Exception(message)
{
    public static TypedError Create(string message, bool present) => new(present ? message : "");

    public static string ReadMessage(TypedError error) => error.Message;

    public static bool Equal(TypedError left, TypedError right) => ReferenceEquals(left, right);

    public override string ToString() => Message.Length == 0 ? "Error" : "Error: " + Message;
}
