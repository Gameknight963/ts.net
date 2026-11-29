using System.Collections.Generic;

public static partial class Js
{
    private sealed class DestructuringState
    {
        internal object Source;
        internal bool ObjectPattern;
        internal int Position;
        internal bool Finished;
        internal List<object> Excluded;
    }

    public static object BeginDestructuring(object source, bool objectPattern)
    {
        if (objectPattern) RequireObject(source);
        else source = Iteration.Start(source);
        return new DestructuringState { Source = source, ObjectPattern = objectPattern };
    }

    public static object ReadDestructuring(object state, object key)
    {
        var cursor = (DestructuringState)state;
        if (cursor.ObjectPattern)
        {
            string name = PropertyKey(key);
            (cursor.Excluded ??= new()).Add(name);
            return IndexGet(cursor.Source, name);
        }
        try {
            if (cursor.Finished || (double)(uint)cursor.Position >= Iteration.Length(cursor.Source)) {
                cursor.Finished = true;
                return Undefined;
            }
            object value = Iteration.Value(cursor.Source, cursor.Position);
            cursor.Position = unchecked(cursor.Position + Iteration.Step(cursor.Source, cursor.Position));
            return value;
        }
        catch {cursor.Finished = true;throw;}
    }

    public static object RestDestructuring(object state, object destination)
    {
        var cursor = (DestructuringState)state;
        if (cursor.ObjectPattern)
            CopyObjectRest(destination, cursor.Source, cursor.Excluded?.ToArray() ?? System.Array.Empty<object>());
        else
        {
            var array = (JsArray)destination;
            while (!cursor.Finished)
            {
                object value = ReadDestructuring(cursor, Undefined);
                if (cursor.Finished) break;
                if (array is NumberArray numbers) numbers.AppendLiteralNumber(Cast<double?>(value, "Iteration value violates number binding type"));
                else array.Append(value);
            }
            cursor.Finished = true;
        }
        return destination;
    }
    public static object SkipDestructuring(object state)
    {
        var cursor = (DestructuringState)state;
        try {
            if (cursor.Finished || (double)(uint)cursor.Position >= Iteration.Length(cursor.Source)) {
                cursor.Finished = true; return Undefined;
            }
            Iteration.Skip(cursor.Source,cursor.Position);
            cursor.Position = unchecked(cursor.Position + Iteration.Step(cursor.Source,cursor.Position));
            return Undefined;
        }
        catch {cursor.Finished = true;throw;}
    }
    public static object CloseDestructuring(object state)
    {
        var cursor = (DestructuringState)state;
        if (!cursor.ObjectPattern && !cursor.Finished) CloseIterationAt(cursor.Source, cursor.Position, false);
        return Undefined;
    }
    public static void CloseDestructuringState(object state, bool suppressError)
    {
        var cursor = (DestructuringState)state;
        if (cursor.ObjectPattern || cursor.Finished) return;
        cursor.Finished = true;
        CloseIterationAt(cursor.Source, cursor.Position, suppressError);
    }
}
