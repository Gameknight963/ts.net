using System;

namespace Example;

public class Failure(string message) : Exception(message)
{
    public int Calls;
    public void Record() => Calls++;
}
public sealed class DerivedFailure(string message) : Failure(message) { }
public static class Provider
{
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    public static void Raise(Failure error) => throw error;

    public static int Predicates;
    public static bool Accept(Failure error)
    {
        Predicates++;
        if (error.Calls > 0) throw new Failure("predicate");
        return true;
    }
}

public static class ExceptionTests
{
    public static void Check(System.Reflection.Assembly library)
    {
        Type api = library.GetType("Errors.Api", true);
        Action<Failure> fail = api.GetMethod("fail").CreateDelegate<Action<Failure>>();
        Action<Failure> filtered = api.GetMethod("filtered").CreateDelegate<Action<Failure>>();
        Action<Failure, Failure> nested = api.GetMethod("nested").CreateDelegate<Action<Failure, Failure>>();
        Action local = api.GetMethod("local").CreateDelegate<Action>();
        Func<Failure, bool> guarded = api.GetMethod("guarded").CreateDelegate<Func<Failure, bool>>();
        Func<Failure, bool> outer = api.GetMethod("outer").CreateDelegate<Func<Failure, bool>>();
        Func<Failure, bool, int> exits = api.GetMethod("exits").CreateDelegate<Func<Failure, bool, int>>();
        Func<Failure, int> catchJump = api.GetMethod("catchJump").CreateDelegate<Func<Failure, int>>();
        Failure counted = new("loop");
        if (exits(counted, true) != 12 || counted.Calls != 6 || exits(counted, false) != 62 || counted.Calls != 12 ||
            catchJump(counted) != 2)
            throw new Exception("Incorrect protected loop exit or cleanup order");
        Failure original = new("original");
        try { fail(original); throw new Exception("Did not throw"); }
        catch (Failure error) when (ReferenceEquals(original, error) && error.Calls == 0)
        {
            if (error.Calls != 1) throw new Exception("Expected finally after filter evaluation");
        }
        try { local(); throw new Exception("Missing local exception"); }
        catch (Failure error) when (error.GetType().FullName == "Errors.Custom" && error.Message == "local") { }

        DerivedFailure match = new("match");
        if (!outer(match) || match.Calls != 2)
            throw new Exception("Expected one catch and one finally on return");
        Failure mismatch = new("mismatch");
        try { guarded(mismatch); throw new Exception("Caught the wrong type"); }
        catch (Failure error) when (ReferenceEquals(mismatch, error))
        {
            if (error.Calls != 1 || !error.StackTrace.Contains("Provider.Raise"))
                throw new Exception("Lost finally or original exception stack");
        }
        if (outer(mismatch) || mismatch.Calls != 3)
            throw new Exception("Expected finally and an outer catch");

        Failure denied = new("not handled");
        try { filtered(denied); throw new Exception("Exception filter ignored"); }
        catch (Failure error) when (ReferenceEquals(error, denied) && error.StackTrace.Contains("Provider.Raise")) { }
        filtered(original);
        if (original.Calls != 2) throw new Exception("Exception filter rejected a valid input");
        try { nested(original, denied); throw new Exception("Lost outer exception"); }
        catch (Failure error) when (ReferenceEquals(original, error)) { }
        try { nested(denied, original); throw new Exception("Lost inner exception"); }
        catch (Failure error) when (ReferenceEquals(original, error) && error.StackTrace.Contains("Provider.Raise")) { }
        foreach (string name in new string[] { "deniedByCount", "allowedByCount", "acceptOrThrow" })
        {
            Func<Failure, bool> check = api.GetMethod(name).CreateDelegate<Func<Failure, bool>>();
            DerivedFailure rejected = new(name);
            try { check(rejected); throw new Exception("Missed count check"); }
            catch (Failure error) when (ReferenceEquals(error, rejected) && error.StackTrace.Contains("Provider.Raise")) { }
            rejected.Record();
            if (!check(rejected) || rejected.Calls != 2) throw new Exception("Missing accepted branch");
            try { check(original); throw new Exception("Missed type check"); }
            catch (Failure error) when (ReferenceEquals(error, original)) { }
        }
        Provider.Predicates = 0;
        Action<Failure> predicate = api.GetMethod("predicate").CreateDelegate<Action<Failure>>();
        try { predicate(original); throw new Exception("Incorrect type guard"); }
        catch (Failure error) when (ReferenceEquals(error, original) && Provider.Predicates == 0) { }
        DerivedFailure accepted = new("accepted");
        try { predicate(accepted); throw new Exception("Lost fallthrough throw"); }
        catch (Failure error) when (ReferenceEquals(error, accepted) && accepted.Calls == 1 && Provider.Predicates == 1) { }
        try { predicate(accepted); throw new Exception("Lost predicate error"); }
        catch (Failure error) when (error.Message == "predicate" && Provider.Predicates == 2) { }
        Func<Failure, bool, bool> again = api.GetMethod("again").CreateDelegate<Func<Failure, bool, bool>>();
        Action<Failure, Failure, bool> shadow = api.GetMethod("shadow").CreateDelegate<Action<Failure, Failure, bool>>();
        System.Reflection.MethodBody bare = again.Method.GetMethodBody();
        if (bare.ExceptionHandlingClauses.Count != 2 || bare.ExceptionHandlingClauses[0].CatchType != typeof(Exception) ||
            bare.ExceptionHandlingClauses[1].Flags != System.Reflection.ExceptionHandlingClauseOptions.Finally)
            throw new Exception("Expected a bare catch and a finally");
        Failure untyped = new("untyped");
        if (!again(untyped, false) || untyped.Calls != 1) throw new Exception("Missing finally after handled error");
        try { again(untyped, true); throw new Exception("Missing bare rethrow"); }
        catch (Failure error) when (ReferenceEquals(error, untyped) && error.StackTrace.Contains("Provider.Raise"))
        {
            if (untyped.Calls != 2) throw new Exception("Missing finally after rethrow");
        }
        try { shadow(original, denied, true); throw new Exception("Missing inner rethrow"); }
        catch (Failure error) when (ReferenceEquals(error, denied)) { }
        try { shadow(original, denied, false); throw new Exception("Missing outer rethrow"); }
        catch (Failure error) when (ReferenceEquals(error, original)) { }
        System.Reflection.MethodBody body = guarded.Method.GetMethodBody();
        if (body.ExceptionHandlingClauses.Count != 2 ||
            body.ExceptionHandlingClauses[0].CatchType != typeof(DerivedFailure) ||
            body.ExceptionHandlingClauses[1].Flags != System.Reflection.ExceptionHandlingClauseOptions.Finally)
            throw new Exception("Expected a CLR catch nested inside finally");
    }
}
