namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        readonly Dictionary<int, int> switchBindings = [];

        void AllocateSwitchBindings()
        {
            if (!owner.NoDynamic) return;
            foreach (var (symbol, node) in slots)
            {
                if (Captured(symbol) || !Paired(owner.StorageType(node)) ||
                    !owner.captures.Bindings.TryGetValue(symbol, out var binding) ||
                    binding.IsVar || binding.IsParameter || binding.Source.kind != NodeKind.Variable ||
                    binding.Scope <= 0 || N(binding.Scope).kind != NodeKind.Switch)
                    continue;

                switchBindings.Add(symbol, binding.Scope);
                Line($"%ready{symbol} = \"tsnet.local\"() : () -> memref<1xi1>");
            }
        }

        void SetSwitchBindingReady(int symbol, Value ready) =>
            Line($"memref.store {ready.Name}, %ready{symbol}[%zero_index] : memref<1xi1>");

        void ResetSwitchBindings(int scope)
        {
            foreach (var (symbol, ownerScope) in switchBindings)
            {
                if (ownerScope != scope) continue;
                var missing = Boolean(false);
                var payload = owner.StorageType(slots[symbol]) switch
                {
                    "f64" => Constant(0),
                    "i1" => missing,
                    _ => Text("")
                };
                WriteLocal(symbol, payload with { Defined = missing.Name });
                SetSwitchBindingReady(symbol, missing);
            }
        }

        void CheckSwitchBinding(int symbol)
        {
            if (!switchBindings.ContainsKey(symbol) || initialized.Contains(symbol)) return;
            var ready = Instruction($"memref.load %ready{symbol}[%zero_index] : memref<1xi1>", "i1");
            Effect("__tsnet_check_initialized", ready);
        }
    }
}
