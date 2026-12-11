using System;

public class TypedError : Exception
{
    protected TypedError(string message, bool present) : base(present ? message : "")
    {
    }

    public static TypedError Create(string message, bool present) => new(message, present);

    public static TypedError CreateObjectToken() => new ObjectToken();

    sealed class ObjectToken() : TypedError("", false)
    {
        public override string ToString() => "[object Object]";
    }

    public static string ReadMessage(TypedError error) => error.Message;

    public static bool Equal(TypedError left, TypedError right) => ReferenceEquals(left, right);

    public override string ToString() => Message.Length == 0 ? "Error" : "Error: " + Message;
}
