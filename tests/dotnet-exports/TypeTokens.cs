using System;
using System.Reflection;
using System.Reflection.Emit;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Example;

internal static class TypeTokenTests
{
    public static void Check(Assembly library)
    {
        Type player = library.GetType("Framework.Player", true);
        if ((player.Attributes & (TypeAttributes)0x2000) == 0 ||
            player.GetConstructor(Type.EmptyTypes).GetCustomAttribute<JsonConstructorAttribute>() == null ||
            player.GetField("name").GetCustomAttribute<JsonPropertyNameAttribute>()?.Name != "username" ||
            JsonSerializer.Serialize(Activator.CreateInstance(player), player) != "{\"display\":\"user\"}")
            throw new Exception("Incorrect serialization attributes on the class, constructor, field or property");

        Type tokens = library.GetType("Jobs.Tokens", true);
        Type lookup = library.GetType("Jobs.Lookup`1", true).MakeGenericType(typeof(int));
        Type Call(string name) => tokens.GetMethod(name).CreateDelegate<Func<Type>>()();
        if (Call("local") != lookup || Call("pair") != typeof((int, string)) ||
            Call("small") != typeof(byte) || Call("vector") != typeof(string[]) || Call("array") != typeof(double[]) ||
            Call("field") != typeof(int) || Call("element") != typeof(int) ||
            tokens.GetMethod("method").CreateDelegate<Func<string>>()() != "inspect" ||
            tokens.GetMethod("reflect").CreateDelegate<Func<Type, string>>()(lookup) != "inspect")
            throw new Exception("Incorrect reflected type or member");

        MethodInfo generic = tokens.GetMethod("token");
        foreach (Type type in new Type[] { typeof(int), typeof(string), typeof(TypeTokenTests), typeof(Guid[,]) })
            if (generic.MakeGenericMethod(type).CreateDelegate<Func<Type>>()() != type)
                throw new Exception("Generic type identity lost");
        MethodInfo inspect = lookup.GetMethod("inspect").MakeGenericMethod(typeof(Guid));
        if (inspect.CreateDelegate<Func<Type>>(Activator.CreateInstance(lookup))() != typeof((int, Guid)))
            throw new Exception("Mixed class and method type parameters");

        foreach (MethodInfo method in new MethodInfo[] { generic, inspect, tokens.GetMethod("small") })
        {
            byte[] body = method.GetMethodBody().GetILAsByteArray();
            bool afterToken = false, found = false;
            foreach ((OpCode code, int operand) in IlInstructions.Read(body))
            {
                if (afterToken && code == OpCodes.Call &&
                    method.Module.ResolveMethod(BitConverter.ToInt32(body, operand)) == typeof(Type).GetMethod(nameof(Type.GetTypeFromHandle)))
                    found = true;
                if (code == OpCodes.Box || code == OpCodes.Newobj) throw new Exception("Unexpected allocation getting a type");
                afterToken = code == OpCodes.Ldtoken;
            }
            if (!found) throw new Exception("Expected ldtoken and Type.GetTypeFromHandle");
        }
    }
}
