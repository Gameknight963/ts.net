using System;
using System.Linq;
using System.Reflection;

namespace Example;

[AttributeUsage(AttributeTargets.Method | AttributeTargets.Constructor, AllowMultiple = true)]
public abstract class MethodTagAttribute : Attribute
{
    public string Category { get; set; }
}

public enum Level : byte { Low, High = 255 }

public sealed class DetailsAttribute(double weight, byte[] codes) : MethodTagAttribute
{
    public double Weight { get; } = weight;
    public byte[] Codes { get; } = codes;
    public Level Level;
    public Level[] Levels { get; set; }
    public Type Owner { get; set; }
    public object Extra { get; set; }
    public char Prefix;
    public ulong Mask;
    public string[] Labels { get; set; }
    public string ReadOnly => "no";
    public static int Shared;
}

public sealed class RelatedAttribute(params Type[] types) : MethodTagAttribute
{
    public Type[] Types { get; } = types;
}

public sealed class ChoiceAttribute : Attribute
{
    public ChoiceAttribute(int value) { Selected = "int"; }
    public ChoiceAttribute(double value) { Selected = "double"; }
    public ChoiceAttribute(object value) { Selected = "object"; }
    public string Selected { get; }
}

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
        if (assembly.EntryPoint?.GetCustomAttribute<STAThreadAttribute>() == null ||
            assembly.GetCustomAttribute<CLSCompliantAttribute>()?.IsCompliant != true ||
            assembly.ManifestModule.GetCustomAttribute<CLSCompliantAttribute>()?.IsCompliant != false)
            throw new Exception("Incorrect entry point, assembly or module attributes");
        Type contract = assembly.GetType("RefVectors.IPlayer", true);
        PropertyInfo contractName = contract.GetProperty("Name");
        MethodInfo lookup = contract.GetMethod("Find");
        if (contract.GetCustomAttribute<ObsoleteAttribute>()?.Message != "interface" ||
            !contractName.CanWrite || contractName.GetCustomAttribute<ObsoleteAttribute>()?.Message != "name" ||
            contractName.GetMethod.IsDefined(typeof(ObsoleteAttribute)) || contractName.SetMethod.IsDefined(typeof(ObsoleteAttribute)) ||
            lookup.GetCustomAttribute<ObsoleteAttribute>()?.Message != "lookup" ||
            lookup.GetParameters()[0].GetCustomAttribute<ArgumentAttribute>()?.Text != "key" ||
            !lookup.ReturnParameter.IsDefined(typeof(System.Diagnostics.CodeAnalysis.MaybeNullAttribute)))
            throw new Exception("Incorrect interface member attributes");
        Type player = assembly.GetType("RefVectors.Player", true);
        PropertyInfo name = player.GetProperty("Name");
        if (name.GetCustomAttribute<ObsoleteAttribute>()?.Message != "property" ||
            name.GetMethod.GetCustomAttribute<LabelAttribute>()?.Name != "getter" ||
            name.GetMethod.IsDefined(typeof(ObsoleteAttribute)) ||
            name.SetMethod.IsDefined(typeof(LabelAttribute)) ||
            player.GetProperty("Other").GetCustomAttribute<ObsoleteAttribute>()?.Message != "write only" ||
            player.GetProperty("Title").GetCustomAttribute<ObsoleteAttribute>()?.Message != "title")
            throw new Exception("Incorrect property or accessor attribute target");
        MethodInfo find = player.GetMethod("Find");
        if (find.GetCustomAttribute<DetailsAttribute>() is not
            { Weight: 0.25, Codes: [1, 2], Category: "inherited", Level: Level.High, Levels: [Level.Low, Level.High],
              Mask: ulong.MaxValue, Labels: ["a", null] } playerDetails || playerDetails.Owner != player ||
            find.GetCustomAttribute<RelatedAttribute>() is not { Category: "related" } related ||
            !related.Types.SequenceEqual([typeof(string), player, typeof(int), typeof(string[]), typeof((int, string))]))
            throw new Exception("Incorrect arguments on attribute factories");
        MethodInfo main = assembly.GetType("RefVectors.Attributes", true).GetMethod("main");
        if (main.GetCustomAttribute<ObsoleteAttribute>() is not { Message: "main", DiagnosticId: "EX001" } ||
            main.CreateDelegate<Func<string>>()() != "label=separate class" ||
            !player.IsDefined(typeof(DeferredAttribute), false) ||
            player.GetConstructor(Type.EmptyTypes).GetCustomAttribute<LabelAttribute>()?.Name != "new" ||
            player.GetMethod("Read").GetCustomAttribute<ObsoleteAttribute>()?.Message != "static" ||
            !find.GetCustomAttributes<LabelAttribute>().Select(label => label.Name).Order().SequenceEqual(["decorated", "direct"]) ||
            find.GetParameters()[0].GetCustomAttribute<ArgumentAttribute>()?.Text != "identifier" ||
            !find.ReturnParameter.IsDefined(typeof(System.Diagnostics.CodeAnalysis.MaybeNullAttribute), false))
            throw new Exception("Incorrect CLR attribute target");
        Type service = assembly.GetType("Jobs.Service", true);
        if (service.GetField("Number").GetCustomAttribute<ChoiceAttribute>()?.Selected != "int" ||
            service.GetField("<Ratio>k__BackingField", BindingFlags.Static | BindingFlags.NonPublic)
                .GetCustomAttribute<ChoiceAttribute>()?.Selected != "double")
            throw new Exception("Incorrect field attributes");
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
        MethodInfo run = service.GetMethod("Run");
        DetailsAttribute details = run.GetCustomAttribute<DetailsAttribute>();
        if (details is not { Weight: 0.5, Codes: [0, 255], Category: "named", Level: Level.High, Levels: [Level.Low, Level.High],
            Extra: 17, Prefix: '#', Mask: ulong.MaxValue, Labels: ["a", null, "b"] } || details.Owner != service ||
            run.GetCustomAttribute<ChoiceAttribute>().Selected != "int")
            throw new Exception("Incorrect attribute literal types or named values");
        CustomAttributeData metadata = run.CustomAttributes.Single(a => a.AttributeType == typeof(DetailsAttribute));
        if (metadata.NamedArguments.Count != 8 || !metadata.NamedArguments.Single(a => a.MemberName == "Level").IsField ||
            metadata.NamedArguments.Single(a => a.MemberName == "Category").IsField)
            throw new Exception("Incorrect named argument metadata");
        if (service.GetMethod("Read").GetCustomAttribute<DetailsAttribute>() is not { Codes: null, Labels: [], Extra: "boxed" } read || read.Owner != typeof(int))
            throw new Exception("Null and empty attribute arrays were not preserved");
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
            reflect.CreateDelegate<Func<string>>()() != "local:direct:named")
            throw new Exception("Could not read CLR attributes from TypeScript");
    }
}
