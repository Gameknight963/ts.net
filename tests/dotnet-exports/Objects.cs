using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;

namespace Example;

#nullable enable
public sealed class Notes
{
    public string? Label;
    public string Name = "first";
    public static string? Header;
    public string?[] Words = [null, "word"];
}

public static class ObjectCalls
{
    public static T? Optional<T>(T? value = null) where T : class => value;
    public static object? Maybe(object value, bool keep) => keep ? value : null;
    public static int[]? Items(int[]? input = null) => input;
    public static int Calls { get; private set; }
    public static int[] MakeItems() { Calls++; return [12]; }
    public static int[] Empty() => [];
    public static string[,]? Matrix(string[,]? input) => input;
    public static int[][]? Rows(int[][]? input) => input;
    public static string?[] TextItems() => [null, "value"];
    public static Box<string?> TextBox() => new(null);
    public static Box<string?[]?>? TextGroup() => new(TextItems());
    public static string? Text(string? value) => value;
    public static string? MissingText() => null;
    public static object? Pass(object? item) => item;
    public static object Fallback(object? input, object other) => input ?? other;
    public static object Echo(object value) => value;
    public static object[] Pair(object first, object second) => [first, second];
    public static bool Same(object left, object right) => ReferenceEquals(left, right);
    public static string Kind(object value) => value.GetType().Name;
}

#nullable restore
internal static class ObjectTests
{
    public static void Check(Assembly assembly)
    {
        Type api = assembly.GetType("Jobs.Objects", true);
        Func<object, object> echo = api.GetMethod("echo").CreateDelegate<Func<object, object>>();
        Func<T, object> Box<T>() => api.GetMethod("wrap").MakeGenericMethod(typeof(T)).CreateDelegate<Func<T, object>>();
        Func<object, T> Cast<T>() => api.GetMethod("unwrap").MakeGenericMethod(typeof(T)).CreateDelegate<Func<object, T>>();
        object instance = new();
        NullabilityInfoContext context = new();
        MethodInfo maybe = api.GetMethod("maybe");
        MethodInfo fallback = api.GetMethod("fallback");
        MethodInfo pick = assembly.GetType("Jobs.Optional", true).GetMethod("Pick");
        if (context.Create(maybe.ReturnParameter).ReadState != NullabilityState.Nullable ||
            context.Create(maybe.GetParameters()[0]).ReadState != NullabilityState.NotNull ||
            context.Create(fallback.ReturnParameter).ReadState != NullabilityState.NotNull ||
            context.Create(fallback.GetParameters()[0]).ReadState != NullabilityState.Nullable ||
            context.Create(fallback.GetParameters()[1]).ReadState != NullabilityState.NotNull ||
            context.Create(pick.ReturnParameter).ReadState != NullabilityState.Nullable ||
            pick.GetParameters().Any(input => context.Create(input).ReadState != NullabilityState.Nullable))
            throw new Exception("Incorrect reference nullability");
        if (maybe.CreateDelegate<Func<object, bool, object>>()(instance, false) != null ||
            fallback.CreateDelegate<Func<object, object, object>>()(null, instance) != instance ||
            pick.Invoke(Activator.CreateInstance(pick.DeclaringType), [null, instance]) != instance)
            throw new Exception("Nullable class results");
        MethodInfo maybeItems = api.GetMethod("maybeItems");
        Func<int[], bool, int[]> select = maybeItems.CreateDelegate<Func<int[], bool, int[]>>();
        Func<int[], int[], int[]> itemsOr = api.GetMethod("itemsOr").CreateDelegate<Func<int[], int[], int[]>>();
        int[] numbers = [5];
        int[] empty = [];
        if (select(numbers, true) != numbers || select(numbers, false) != null ||
            itemsOr(empty, numbers) != empty || numbers[0] != 5 || itemsOr(null, numbers) != numbers || numbers[0] != 17)
            throw new Exception("Nullable vector identity or mutation lost");
        MethodInfo matrix = api.GetMethod("matrix");
        MethodInfo listMethod = api.GetMethod("list");
        Func<List<string>, List<string>> echoList = listMethod.CreateDelegate<Func<List<string>, List<string>>>();
        List<string> labels = ["one"];
        NullabilityInfo listInfo = context.Create(listMethod.ReturnParameter);
        if (echoList(labels) != labels || echoList(null) != null || listInfo.ReadState != NullabilityState.Nullable ||
            listInfo.GenericTypeArguments[0].ReadState != NullabilityState.NotNull)
            throw new Exception("Incorrect generic reference nullability");
        MethodInfo rows = api.GetMethod("rows");
        Func<string[,], string[,]> echoMatrix = matrix.CreateDelegate<Func<string[,], string[,]>>();
        Func<int[][], int[][]> echoRows = rows.CreateDelegate<Func<int[][], int[][]>>();
        string[,] text = new string[1, 1];
        int[][] values = [numbers];
        if (echoMatrix(text) != text || echoMatrix(null) != null || echoRows(values) != values || echoRows(null) != null)
            throw new Exception("Nullable array dimensions or identity lost");
        foreach (MethodInfo method in new[] { matrix, rows })
        {
            foreach (ParameterInfo slot in new[] { method.ReturnParameter, method.GetParameters()[0] })
            {
                NullabilityInfo annotation = context.Create(slot);
                if (annotation.ReadState != NullabilityState.Nullable || annotation.ElementType?.ReadState != NullabilityState.NotNull)
                    throw new Exception("Incorrect array nullability");
            }
        }
        MethodInfo textItems = api.GetMethod("textItems");
        ParameterInfo[] inputs = textItems.GetParameters();
        if (context.Create(inputs[0]).ElementType?.ReadState != NullabilityState.Nullable ||
            context.Create(inputs[1]).ElementType?.ReadState != NullabilityState.NotNull ||
            context.Create(textItems.ReturnParameter).ElementType?.ReadState != NullabilityState.Nullable)
            throw new Exception("Shared array types lost distinct annotations");
        string[] words = ["first", "second"];
        Func<string[], string[], string[]> edit = textItems.CreateDelegate<Func<string[], string[], string[]>>();
        if (edit(words, ["fallback"]) != words || words[0] != null || words[1] != "fallback")
            throw new Exception("Incorrect nullable element mutation");
        MethodInfo textGroups = api.GetMethod("textGroups");
        Func<List<string[]>, List<string[]>> groups = textGroups.CreateDelegate<Func<List<string[]>, List<string[]>>>();
        List<string[]> original = [null, words];
        NullabilityInfo group = context.Create(textGroups.ReturnParameter);
        if (groups(original) != original || group.ReadState != NullabilityState.Nullable ||
            group.GenericTypeArguments[0].ReadState != NullabilityState.Nullable ||
            group.GenericTypeArguments[0].ElementType?.ReadState != NullabilityState.Nullable)
            throw new Exception("Incorrect nested reference annotations");
        MethodInfo textPair = api.GetMethod("textPair");
        Func<KeyValuePair<int, string>, KeyValuePair<int, string>> pair =
            textPair.CreateDelegate<Func<KeyValuePair<int, string>, KeyValuePair<int, string>>>();
        if (pair(new(1, null)).Value != null ||
            context.Create(textPair.ReturnParameter).GenericTypeArguments[1].ReadState != NullabilityState.Nullable)
            throw new Exception("Incorrect generic struct annotations");
        Type caption = assembly.GetType("Jobs.Caption", true);
        object note = Activator.CreateInstance(caption, [null]);
        FieldInfo label = caption.GetField("label");
        if (label.FieldType != typeof(string) || label.GetValue(note) != null ||
            context.Create(label).ReadState != NullabilityState.Nullable ||
            context.Create(caption.GetField("name")).ReadState != NullabilityState.NotNull ||
            context.Create(caption.GetField("words")).ElementType?.ReadState != NullabilityState.Nullable)
            throw new Exception("Incorrect CLR field annotations");
        label.SetValue(note, "set");
        PropertyInfo title = caption.GetProperty("title");
        PropertyInfo header = caption.GetProperty("header");
        if (!IlInstructions.Read(title.GetMethod.GetMethodBody().GetILAsByteArray()).Any(op => op.Code == OpCodes.Ldfld) ||
            !IlInstructions.Read(title.SetMethod.GetMethodBody().GetILAsByteArray()).Any(op => op.Code == OpCodes.Stfld))
            throw new Exception("Expected direct CLR field reads and writes");
        if (!Equals(title.GetValue(note), "set") || header.GetValue(null) != null)
            throw new Exception("Incorrect property initialization");
        title.SetValue(note, null);
        header.SetValue(null, "shared");
        if (label.GetValue(note) != null || !Equals(header.GetValue(null), "shared"))
            throw new Exception("Incorrect nullable property writes");
        Type entry = assembly.GetType("Jobs.Entry", true);
        Type contract = assembly.GetType("Jobs.IEntry", true);
        object instanceEntry = Activator.CreateInstance(entry, [null, "read"]);
        PropertyInfo fieldProperty = entry.GetProperty("label");
        fieldProperty.SetValue(instanceEntry, "updated");
        if (!Equals(contract.GetProperty("label").GetValue(instanceEntry), "updated") ||
            !Equals(entry.GetProperty("key").GetValue(instanceEntry), "read"))
            throw new Exception("Nullable interface property lost its value");
        foreach (PropertyInfo property in new[] { title, header, fieldProperty, entry.GetProperty("key"),
            contract.GetProperty("label"), contract.GetProperty("key") })
            if (context.Create(property).ReadState != NullabilityState.Nullable ||
                context.Create(property.GetMethod.ReturnParameter).ReadState != NullabilityState.Nullable ||
                property.SetMethod != null && context.Create(property.SetMethod.GetParameters()[0]).ReadState != NullabilityState.Nullable)
                throw new Exception("Incorrect property nullability on " + property.Name);
        MethodInfo maybeText = api.GetMethod("maybeText");
        MethodInfo describe = api.GetMethod("describe");
        Func<string, bool, string> produce = maybeText.CreateDelegate<Func<string, bool, string>>();
        Func<string, string> read = describe.CreateDelegate<Func<string, string>>();
        Func<string, string> orFail = api.GetMethod("orFail").CreateDelegate<Func<string, string>>();
        if (context.Create(maybeText.ReturnParameter).ReadState != NullabilityState.Nullable ||
            context.Create(maybeText.GetParameters()[0]).ReadState != NullabilityState.NotNull ||
            context.Create(describe.ReturnParameter).ReadState != NullabilityState.NotNull ||
            context.Create(describe.GetParameters()[0]).ReadState != NullabilityState.Nullable ||
            produce("test", false) != null || produce("", true) != "" || read(null) != "absent" ||
            read("") != "empty" || read("null") != "null" || orFail("") != "" || orFail("ok") != "ok")
            throw new Exception("Incorrect nullable string handling");
        if (echo(instance) != instance || echo(null) != null || Box<object>()(instance) != instance ||
            Cast<object>()(instance) != instance || Cast<string>()(null) != null || Box<int?>()(null) != null)
            throw new Exception("Object identity lost");
        object small = Box<byte>()(3);
        if (small is not byte || Cast<byte>()(small) != 3) throw new Exception("Boxing widened a byte");
        try { Cast<int>()(small); throw new Exception("Invalid unboxing accepted"); }
        catch (InvalidCastException) { }

        object[] items = new object[5];
        Func<object[], object[]> pack = api.GetMethod("pack").CreateDelegate<Func<object[], object[]>>();
        if (pack(items) != items || items[0] is not (byte)12 || items[1] is not 2.5f ||
            items[2] is not DayOfWeek.Friday || items[3] is not "ok" || items[4] != items)
            throw new Exception("Object array contents or identity changed");
        List<object> list = new();
        Func<List<object>, object, bool> collect = api.GetMethod("collect").CreateDelegate<Func<List<object>, object, bool>>();
        if (!collect(list, instance) || list[0] != instance || list[1] is not 42)
            throw new Exception("Incorrect object list");
        Func<object, int> readInt = api.GetMethod("readInt").CreateDelegate<Func<object, int>>();
        Func<object, string> readString = api.GetMethod("readString").CreateDelegate<Func<object, string>>();
        if (readInt(list[1]) != 42 || readString(null) != null || readString(items[3]) != items[3] as string)
            throw new Exception("Incorrect object conversion");
        try { readString(instance); throw new Exception("Invalid reference cast accepted"); }
        catch (InvalidCastException) { }
        OpCode[] Body(string method) => IlInstructions.Read(api.GetMethod(method).GetMethodBody().GetILAsByteArray())
            .Select(item => item.Code).ToArray();
        if (!Body("maybeItems").Contains(OpCodes.Ldnull) || !Body("itemsOr").Contains(OpCodes.Ceq) ||
            Body("itemsOr").Contains(OpCodes.Box) || Body("itemsOr").Contains(OpCodes.Newarr))
            throw new Exception("Expected a CLR array reference comparison");
        if (!Body("maybeText").Contains(OpCodes.Ldnull) || Body("describe").Contains(OpCodes.Box))
            throw new Exception("Expected direct CLR null strings");
        if (!Body("wrap").Contains(OpCodes.Box) || !Body("unwrap").Contains(OpCodes.Unbox_Any) ||
            !Body("readString").Contains(OpCodes.Castclass) || Body("echo").Contains(OpCodes.Box) ||
            Body("pack").Count(opcode => opcode == OpCodes.Box) != 3)
            throw new Exception("Expected direct CLR object conversions");
    }
}
