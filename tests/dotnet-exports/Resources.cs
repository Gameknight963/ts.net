using System;
using System.Reflection;
using System.Linq;
using System.Reflection.Emit;

namespace Example;

public sealed class Lease(int id) : IDisposable
{
    public static int Order;
    public int Value => id;
    public static Lease Open(int code) => code > 0 ? new(code) : throw new Failure("open");

    public void Dispose()
    {
        Order = Order * 10 + id;
        if (id == 9) throw new Failure("cleanup");
    }
}

public readonly struct Ticket(int id) : IDisposable
{
    public void Dispose() => throw new Exception("Public Dispose instead of IDisposable.Dispose");
    void IDisposable.Dispose() => Lease.Order = Lease.Order * 10 + id;
}

public static class ResourceTests
{
    public static void Check(Assembly library)
    {
        Type api = library.GetType("Resources.Api", true);
        MethodInfo acquire = api.GetMethod("acquire");
        Func<Lease, int, int> use = acquire.CreateDelegate<Func<Lease, int, int>>();
        if (acquire.GetMethodBody().ExceptionHandlingClauses.Count != 2)
            throw new Exception("Missing nested cleanup handlers");
        foreach (ExceptionHandlingClause clause in acquire.GetMethodBody().ExceptionHandlingClauses)
            if (clause.Flags != ExceptionHandlingClauseOptions.Finally)
                throw new Exception("Expected finally for each resource");

        if (Lease.Order != 7) throw new Exception("Module resource was not released");
        MethodInfo ticket = api.GetMethod("ticket");
        OpCode[] codes = IlInstructions.Read(ticket.GetMethodBody().GetILAsByteArray())
            .Select(instruction => instruction.Code).ToArray();
        if (!codes.Contains(OpCodes.Constrained) || codes.Contains(OpCodes.Box))
            throw new Exception("Expected a constrained call to IDisposable.Dispose");
        Lease.Order = 0;
        if (use(new(1), 2) != 2 || Lease.Order != 21) throw new Exception("Incorrect release order");
        Lease.Order = 0;
        if (use(null, 3) != 3 || Lease.Order != 3) throw new Exception("Null resource");
        api.GetMethod("close").CreateDelegate<Action<Lease>>()(new(4));
        if (Lease.Order != 34) throw new Exception("Explicit Symbol.dispose call");

        ticket.CreateDelegate<Action<Ticket>>()(new(5));
        if (Lease.Order != 345) throw new Exception("Struct resource");

        void ExpectFailure(int code, string message, int order)
        {
            Lease.Order = 0;
            try { use(new(1), code); throw new Exception("Missing failure in " + message); }
            catch (Failure error) when (error.Message == message)
            {
                if (Lease.Order != order) throw new Exception("Incorrect release order after " + message);
            }
        }
        ExpectFailure(0, "open", 1);
        ExpectFailure(8, "body", 81);
        ExpectFailure(9, "cleanup", 91);
    }
}
