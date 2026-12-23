using System;

public class TypedError : Exception
{
    [ThreadStatic] static TypedError pendingStop;

    protected TypedError(string message, bool present) : base(present ? message : "")
    {
    }

    public static TypedError Create(string message, bool present) => new(message, present);

    public static bool IsPresent(TypedError error) => error is not null;

    public static TypedError CreateObjectToken() => new ObjectToken(false);

    public static TypedError CreateBranchStopToken() => new ObjectToken(true);

    public static void SignalStop(TypedError token)
    {
        if (token is not ObjectToken { BranchStop: true }) throw token;
        pendingStop = token;
    }

    public static bool HasPendingStop() => pendingStop != null;

    public static TypedError TakePendingStop()
    {
        var token = pendingStop;
        pendingStop = null;
        return token;
    }

    sealed class ObjectToken(bool branchStop) : TypedError("", false)
    {
        internal bool BranchStop { get; } = branchStop;
        public override string ToString() => "[object Object]";
    }

    public static string ReadMessage(TypedError error) => error.Message;

    public static bool Equal(TypedError left, TypedError right) => ReferenceEquals(left, right);

    public override string ToString() => Message.Length == 0 ? "Error" : "Error: " + Message;
}
