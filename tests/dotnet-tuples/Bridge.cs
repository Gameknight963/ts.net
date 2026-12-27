using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using Jobs;

namespace Example;

public static class Bridge
{
    public static (int a, int b, int c, int d, int e, int f, int g, int h, (int id, string name) last) Row()
    {
        return Pairs.row((1, 2, 3, 4, 5, 6, 7, 8, (9, "nine")));
    }

    public static (int balance, string note) Adjust((int start, string text) pair)
    {
        (int code, string label) original = Pairs.create(pair.start, pair.text);
        if (Pairs.row(Row()).last.name != "nine" || Pairs.row(Row()).h != 8)
            throw new Exception("Incorrect long tuple");
        if (new Converter().Rename(original).text != pair.text || Pairs.create(pair.start, pair.text).code != pair.start ||
            Pairs.nest(7, original).data.code != pair.start || Pairs.nest(7, original).data.Item2 != pair.text)
            throw new Exception("Incorrect tuple names or values");
        TupleElementNamesAttribute names = typeof(Pairs).GetMethod("shifted")
            .GetParameters()[0].GetCustomAttribute<TupleElementNamesAttribute>();
        if (names?.TransformNames is not ["code", "label"]) throw new Exception("Missing parameter names");
        return (Pairs.shifted(original).number, Pairs.shifted(original).description);
    }
}
