using System.Text;

namespace Tsnet.Mlir;

internal static partial class MlirAssemblyEmitter
{
    // Immutable constant layouts are shared by the emitted assembly. The runtime
    // helper remains the general-object fallback when a layout is not constant.
    sealed class ObjectStorageEmitter(Plan plan, int program, int runtime)
    {
        static readonly MlirExternalBinding Binding = new("Tsnet.Runtime", "", "Js", "MlirObjectFields");
        readonly Dictionary<string, int> layouts = new(StringComparer.Ordinal);
        int createLayout;
        internal int CreateMethod { get; private set; }

        internal bool TryLayout(Function target, MlirOperation call, Dictionary<int, MlirOperation> definitions,
            IReadOnlyDictionary<string, MlirExternalBinding>? bindings, out int getter)
        {
            getter = 0;
            if (!target.Source.Blocks.IsEmpty || bindings == null || !bindings.TryGetValue(target.Name, out var binding) || binding != Binding ||
                target.Output != new Storage(Kind.Value) || target.Inputs.Length != 5 || target.Inputs[0] != new Storage(Kind.Int32) ||
                target.Inputs.Skip(1).Any(input => input != new Storage(Kind.String))) return false;
            if (!definitions.TryGetValue(call.Operands[0], out var countOp) || countOp.Name != "arith.constant") return false;
            var countValue = countOp.Attributes.FirstOrDefault(a => Text(a.NameHex) == "value")?.Value;
            if (countValue?.Kind != "integer" || countValue.Width != 32 || Bits(countValue) is < 1 or > 4) return false;
            int count = (int)Bits(countValue);
            var names = new string[count]; var bytes = new byte[count][];
            for (int i = 0; i < count; i++) {
                if (!definitions.TryGetValue(call.Operands[i + 1], out var op) || op.Name != "tsnet.string_constant") return false;
                var value = op.Attributes.FirstOrDefault(a => Text(a.NameHex) == "value")?.Value;
                if (value?.Kind != "string" || value.Hex == null) return false;
                bytes[i] = Convert.FromHexString(value.Hex);
                using var stream = new MemoryStream();
                using (var writer = new BinaryWriter(stream, Encoding.UTF8, true)) { writer.Write(bytes[i].Length); writer.Write(bytes[i]); }
                stream.Position = 0;
                using var reader = new BinaryReader(stream, Encoding.UTF8, true);
                names[i] = AssemblyPlan.Text(reader);
                for (int j = 0; j < i; j++) if (names[j] == names[i]) return false;
            }
            var key = new StringBuilder().Append(count).Append('/');
            foreach (string name in names) key.Append(name.Length).Append(':').Append(name);
            if (layouts.TryGetValue(key.ToString(), out getter)) return true;
            if (createLayout == 0) {
                createLayout = plan.Method(6, runtime, "MlirCreateObjectLayout", -5, [-6, -4, -4, -4, -4]);
                CreateMethod = plan.Method(6, runtime, "MlirObjectAllocated", -5, [-5]);
            }
            int index = layouts.Count;
            int cache = plan.Field(program, -5, "__object_layout" + index);
            int method = getter = plan.Method(5, program, "__object_layout" + index, -5, [], 0x91);
            void I(int opcode, int operand = 0) => plan.Instruction(method, opcode, operand);
            I(0x7e, cache); I(0x25); I(0x3a, 0); I(0x26);
            I(0x20, count);
            for (int i = 0; i < 4; i++) plan.StringBytes(getter, i < count ? bytes[i] : []);
            I(0x28, createLayout); I(0x25); I(0x80, cache); I(-1, 0); I(0x2a);
            layouts.Add(key.ToString(), getter);
            return true;
        }
    }
}
