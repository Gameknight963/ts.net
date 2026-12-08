using static Tsnet.Compiler.CompilerFunctions;
using Tsnet.Mlir;

namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    static void BindNumericMaps(Dictionary<string, MlirExternalBinding> bindings)
    {
        foreach (var (name, method) in new (string, string)[]
        {
            ("new", "Create"), ("new_ordered", "CreateOrdered"), ("reserve", "Reserve"), ("size", "Size"), ("clear", "Clear"),
            ("slots", "SlotCount"), ("live", "IsLive"), ("key", "KeyAt"), ("value", "ValueAt"),
            ("dense", "DenseValues"), ("first_key", "FirstKey"),
            ("set", "Set"), ("get", "Get"), ("has", "Has"), ("delete", "Delete"),
            ("set_raw", "SetRaw"), ("get_raw", "GetRaw"), ("has_raw", "HasRaw"), ("delete_raw", "DeleteRaw")
        })
            bindings.Add("__tsnet_typed_map_" + name, new("Tsnet.Runtime", "", "TypedNumberMap", method));
    }

    void DeclareCollectionMethods()
    {
        module.AppendLine("""
          func.func private @__tsnet_collection_method_guard(!tsnet.value, i32) -> i1
          func.func private @__tsnet_reserve_map_numbers(!tsnet.value, f64, f64)
          func.func private @__tsnet_map_set(!tsnet.value, !tsnet.number, !tsnet.number) -> !tsnet.value
          func.func private @__tsnet_map_get(!tsnet.value, !tsnet.number) -> !tsnet.number
          func.func private @__tsnet_collection_has(!tsnet.value, !tsnet.number) -> i1
          func.func private @__tsnet_collection_delete(!tsnet.value, !tsnet.number) -> i1
          func.func private @__tsnet_map_set_raw(!tsnet.value, f64, f64) -> !tsnet.value
          func.func private @__tsnet_map_get_raw(!tsnet.value, f64) -> !tsnet.number
          func.func private @__tsnet_collection_has_raw(!tsnet.value, f64) -> i1
          func.func private @__tsnet_collection_delete_raw(!tsnet.value, f64) -> i1
          func.func private @__tsnet_typed_map_new() -> !tsnet.numeric_map
          func.func private @__tsnet_typed_map_new_ordered() -> !tsnet.numeric_map
          func.func private @__tsnet_typed_map_slots(!tsnet.numeric_map) -> i32
          func.func private @__tsnet_typed_map_live(!tsnet.numeric_map, i32) -> i1
          func.func private @__tsnet_typed_map_key(!tsnet.numeric_map, i32) -> !tsnet.number
          func.func private @__tsnet_typed_map_value(!tsnet.numeric_map, i32) -> !tsnet.number
          func.func private @__tsnet_typed_map_dense(!tsnet.numeric_map) -> memref<?xf64>
          func.func private @__tsnet_typed_map_first_key(!tsnet.numeric_map) -> f64
          func.func private @__tsnet_typed_map_reserve(!tsnet.numeric_map, f64, f64)
          func.func private @__tsnet_typed_map_size(!tsnet.numeric_map) -> f64
          func.func private @__tsnet_typed_map_clear(!tsnet.numeric_map)
          func.func private @__tsnet_typed_map_set(!tsnet.numeric_map, !tsnet.number, !tsnet.number) -> !tsnet.numeric_map
          func.func private @__tsnet_typed_map_get(!tsnet.numeric_map, !tsnet.number) -> !tsnet.number
          func.func private @__tsnet_typed_map_has(!tsnet.numeric_map, !tsnet.number) -> i1
          func.func private @__tsnet_typed_map_delete(!tsnet.numeric_map, !tsnet.number) -> i1
          func.func private @__tsnet_typed_map_set_raw(!tsnet.numeric_map, f64, f64) -> !tsnet.numeric_map
          func.func private @__tsnet_typed_map_get_raw(!tsnet.numeric_map, f64) -> !tsnet.number
          func.func private @__tsnet_typed_map_has_raw(!tsnet.numeric_map, f64) -> i1
          func.func private @__tsnet_typed_map_delete_raw(!tsnet.numeric_map, f64) -> i1
        """);
    }

    sealed partial class Body
    {
        readonly Dictionary<int, (int Kind, Value Receiver)> collectionMethodCalls = [];
        bool emittingCollectionLoop;

        bool TryCollectionMethodLoop(int entry, Node loop)
        {
            if (emittingCollectionLoop || loop.kind != NodeKind.For || protectedScope != null ||
                owner.captures.Scopes.ContainsKey(entry)) return false;
            bool Local(int symbol) => slots.ContainsKey(symbol) && !Captured(symbol);
            bool Primitive(int symbol) => owner.StorageType(slots[symbol]) is "f64" or "i1";
            bool Mutable(int symbol) => !slots[symbol].constant;
            var calls = AnalyzeCollectionMethodLoop(entry, C, owner.captures.Parents, Local, Primitive, Mutable);
            if (calls == null || calls.Values.Any(call => !initialized.Contains(call.Symbol))) return false;

            var receivers = new Dictionary<int, Value>();
            if (calls.Values.Any(call => owner.captures.NumericMapBindings.Contains(call.Symbol)))
            {
                if (calls.Count == 1 && owner.captures.NumericMapBindings.Contains(calls.Single().Value.Symbol))
                    ReserveMapNumbers(typed: true);
                return false;
            }
            var guards = new HashSet<(int Symbol, int Kind)>();
            var allowed = Boolean(true);
            foreach (var call in calls.Values) {
                if (!receivers.TryGetValue(call.Symbol, out var receiver)) {
                    receiver = Convert(Expression(call.Node), "!tsnet.value", N(call.Node));
                    receivers.Add(call.Symbol, receiver);
                }
                if (guards.Add((call.Symbol, call.Kind))) {
                    var match = Call("__tsnet_collection_method_guard", "i1", receiver, Integer(call.Kind));
                    allowed = Instruction($"arith.andi {allowed.Name}, {match.Name} : i1", "i1");
                }
            }

            string fast = Label(), fallback = Label(), done = Label();
            Line($"cf.cond_br {allowed.Name}, ^{fast}, ^{fallback}");
            var before = new HashSet<int>(initialized);
            emittingCollectionLoop = true;
            try {
                Mark(fast);
                ReserveMapNumbers(typed: false);
                foreach (var (id, call) in calls) collectionMethodCalls.Add(id, (call.Kind, receivers[call.Symbol]));
                Statement(entry);
                collectionMethodCalls.Clear();
                var fastInitialized = initialized;
                Jump(done);

                Mark(fallback);
                initialized = before;
                Statement(entry);
                initialized.IntersectWith(fastInitialized);
                Jump(done);
                Mark(done);
            } finally {
                collectionMethodCalls.Clear();
                emittingCollectionLoop = false;
            }
            return true;

            void ReserveMapNumbers(bool typed)
            {
                if (calls.Count != 1) return;
                var (id, call) = calls.Single();
                if (call.Kind != 0) return;
                var key = N(N(id).children);
                if (key.kind != NodeKind.Name) return;
                int counter = CountedLoopCounter(entry, C, owner.captures.Parents, symbol => Local(symbol) && Primitive(symbol),
                    symbol => !Local(symbol) || Mutable(symbol), false);
                if (counter == 0 || key.symbol != counter) return;
                var binding = N(il_loop_binding(entry, C));
                int bound = N(loop.right).right;
                var upper = N(bound);
                if (upper.kind == NodeKind.Name && !initialized.Contains(upper.symbol)) return;
                var receiver = typed ? Expression(call.Node) : receivers[call.Symbol];
                Effect(typed ? "__tsnet_typed_map_reserve" : "__tsnet_reserve_map_numbers",
                    receiver, Expression(binding.left), NumericValue(Expression(bound), upper));
            }
        }

        Value TypedMapCall(Node call, MlirCapturePlan.MapMethod method)
        {
            var receiver = Expression(N(call.left).left);
            if (method == MlirCapturePlan.MapMethod.Clear)
            {
                Effect("__tsnet_typed_map_clear", receiver);
                return new("", "void");
            }

            string name = method switch
            {
                MlirCapturePlan.MapMethod.Set => "__tsnet_typed_map_set",
                MlirCapturePlan.MapMethod.Get => "__tsnet_typed_map_get",
                MlirCapturePlan.MapMethod.Has => "__tsnet_typed_map_has",
                _ => "__tsnet_typed_map_delete"
            };
            Value Argument(int id)
            {
                var argument = N(id);
                if (argument.kind != NodeKind.Undefined) return Convert(Expression(id), "f64", argument);
                if (argument.left != 0) Expression(argument.left);
                return Constant(0) with { Defined = Boolean(false).Name, Missing = true };
            }
            var key = Argument(call.children);
            bool set = method == MlirCapturePlan.MapMethod.Set;
            var value = set ? Argument(N(call.children).next) : default;
            if (key.Defined == null && (!set || value.Defined == null)) name += "_raw";
            else
            {
                key = Pack(key);
                if (set) value = Pack(value);
            }
            if (set) return Call(name, NumericMapStorage, receiver, key, value);
            if (method == MlirCapturePlan.MapMethod.Get) return Unpack(Call(name, "!tsnet.number", receiver, key));
            return Call(name, "i1", receiver, key);
        }

        Value CollectionMethodCall(Node call, int kind, Value receiver)
        {
            string name = kind switch {
                0 => "__tsnet_map_set", 1 => "__tsnet_map_get", 2 => "__tsnet_collection_has", _ => "__tsnet_collection_delete"
            };
            int first = call.children;
            var key = Convert(Expression(first), "f64", N(first));
            var value = kind == 0 ? Convert(Expression(N(first).next), "f64", N(N(first).next)) : default;
            bool raw = key.Defined == null && (kind != 0 || value.Defined == null);
            if (raw) name += "_raw";
            else {
                key = Pack(key);
                if (kind == 0) value = Pack(value);
            }
            if (kind == 0) return Call(name, "!tsnet.value", receiver, key, value);
            if (kind == 1) return Unpack(Call(name, "!tsnet.number", receiver, key));
            return Call(name, "i1", receiver, key);
        }
    }
}
