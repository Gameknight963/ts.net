using System;
using System.Linq;
using System.Reflection;

namespace Example;

[AttributeUsage(AttributeTargets.Method | AttributeTargets.Constructor, AllowMultiple = true)]
public abstract class MethodTagAttribute : Attribute { }

public sealed class LabelAttribute(string name, int priority, bool visible) : MethodTagAttribute
{
    public string Name { get; } = name;
    public int Priority { get; } = priority;
    public bool Visible { get; } = visible;
}

[AttributeUsage(AttributeTargets.Parameter)]
public sealed class ArgumentAttribute(string text) : Attribute
{
    public string Text { get; } = text;
}

[AttributeUsage(AttributeTargets.Class)]
public sealed class DeferredAttribute : Attribute
{
    public DeferredAttribute() => throw new InvalidOperationException("Only read this attribute as metadata");
}

public static class AttributeTests
{
    public static void Check(Assembly assembly)
    {
        Type service = assembly.GetType("Jobs.Service", true);
        Type tag = assembly.GetType("Jobs.TagAttribute", true);
        Type api = assembly.GetType("Jobs.Attributes", true);
        if (!typeof(Attribute).IsAssignableFrom(tag) || !service.IsDefined(typeof(DeferredAttribute)) ||
            service.CustomAttributes.Single(data => data.AttributeType == tag).ConstructorArguments[0].Value is not "local" ||
            service.GetConstructor(Type.EmptyTypes).GetCustomAttribute<LabelAttribute>()?.Name != "create")
            throw new Exception("Missing class or constructor attributes");
        LabelAttribute[] labels = service.GetMethod("Run").GetCustomAttributes<LabelAttribute>().ToArray();
        if (labels.Length != 2 || !labels.Any(label => label is { Name: "a, \"quoted\" label", Priority: -42, Visible: false }) ||
            !labels.Any(label => label is { Name: "second", Priority: 2, Visible: true }))
            throw new Exception("Incorrect repeated method attributes");
        ParameterInfo optional = api.GetMethod("optional").GetParameters()[0];
        ParameterInfo factor = service.GetMethod("Copy").GetParameters()[1];
        ParameterInfo destination = api.GetMethod("copy").GetParameters()[1];
        if (optional.GetCustomAttribute<ArgumentAttribute>()?.Text != "count" || !optional.IsOptional ||
            optional.DefaultValue is not 42 || factor.GetCustomAttribute<ArgumentAttribute>()?.Text != "factor" ||
            destination.GetCustomAttribute<ArgumentAttribute>()?.Text != "destination" ||
            destination.ParameterType != typeof(int).MakeByRefType())
            throw new Exception("Incorrect CLR parameter metadata");
        MethodInfo reflect = api.GetMethod("reflect");
        if (reflect.GetCustomAttribute<LabelAttribute>() is not { Name: "read", Priority: 10, Visible: true } ||
            reflect.CreateDelegate<Func<string>>()() != "local:direct")
            throw new Exception("Could not read CLR attributes from TypeScript");
    }
}
