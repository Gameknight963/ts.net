public static partial class Js
{
    public static object MlirUsingStack() => new UsingResources();
    public static object MlirUsingAdd(object state, object value, bool asynchronous)
        => asynchronous ? ((UsingResources)state).AddAsync(value) : ((UsingResources)state).Add(value);
    public static void MlirUsingError(object state, object error)
    {
        var stack = (UsingResources)state; stack.Error = error; stack.HasError = true;
    }
    public static object MlirUsingDispose(object state, bool asynchronous)
        => asynchronous ? ((UsingResources)state).DisposeAsync() : ((UsingResources)state).Dispose();
}
