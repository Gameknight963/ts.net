using System;

public class TypedError : Exception
{
    [ThreadStatic] static TypedError pendingStop;
    readonly int nativeKind;

    protected TypedError(string message, bool present) : this(message, present, 0)
    {
    }

    protected TypedError(string message, bool present, int nativeKind) : base(present ? message : "")
    {
        this.nativeKind = nativeKind;
    }

    public static TypedError Create(string message, bool present, int nativeKind) => new(message, present, nativeKind);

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

    sealed class ObjectToken(bool branchStop) : TypedError("", false, -1)
    {
        internal bool BranchStop { get; } = branchStop;
        public override string ToString() => "[object Object]";
    }

    public static string ReadMessage(TypedError error) => error.Message;

    public static string ReadName(TypedError error) => error.nativeKind switch
    {
        1 => "TypeError",
        2 => "RangeError",
        3 => "ReferenceError",
        4 => "SyntaxError",
        5 => "URIError",
        6 => "EvalError",
        _ => "Error"
    };

    public static bool IsInstanceOf(TypedError error, int nativeKind) => error is not null &&
        (nativeKind == 0 ? error.nativeKind >= 0 : error.nativeKind == nativeKind);

    public static bool Equal(TypedError left, TypedError right) => ReferenceEquals(left, right);

    public override string ToString() => Message.Length == 0 ? ReadName(this) : ReadName(this) + ": " + Message;
}
