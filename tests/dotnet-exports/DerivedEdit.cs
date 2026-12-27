using System;
using Jobs;

namespace Example;

public class DerivedEdit : Edit
{
    public DerivedEdit(ref int value) : base(ref value) { }

    public override void Apply(in int input, ref int slot, out int output)
    {
        base.Apply(in input, ref slot, out output);
        output += 10;
    }

    public override ref readonly int Read(in int input) => ref input;

    public static int Check()
    {
        int a = 2;
        Edit first = new(ref a);
        first.Apply(in a, ref a, out a);
        if (a != 7) throw new Exception("Lost aliasing");
        ref readonly int view = ref first.Read(in a);
        first.Select(ref a) = 40;
        if (view != 40) throw new Exception("Returned a copy");
        DerivedEdit derived = new(ref a);
        int amount = 1;
        Use.apply(derived, in amount, ref a, out int total);
        ref readonly int live = ref Use.read(derived, in a);
        if (live != 42 || total != 53) throw new Exception("Incorrect virtual dispatch");
        a++;
        return live;
    }
}
