namespace Tsnet.Mlir;

internal static partial class MlirAssemblyEmitter
{
    sealed record StopFlow(MlirOperation Handler, HashSet<MlirOperation> Throws, HashSet<MlirOperation> Calls);

    // This analysis only specializes a closed synchronous token/catch pair. A regular
    // exception, an unresolved call or a token that escapes keeps the ordinary lowering.
    static StopFlow? FindStopFlow(Function[] functions, string? entry,
        IReadOnlyDictionary<string, MlirExternalBinding>? bindings)
    {
        if (entry == null || bindings == null) return null;
        bool RuntimeBinding(string name, string method) =>
            bindings.TryGetValue(name, out var binding) && binding == new MlirExternalBinding("Tsnet.Runtime", "", "TypedError", method);
        if (!RuntimeBinding("__tsnet_object_throw_token", "CreateObjectToken") ||
            !functions.Any(f => f.Name == "__tsnet_object_throw_token" && f.Source.Blocks.IsEmpty)) return null;
        var bodies = functions.Where(f => !f.Source.Blocks.IsEmpty).ToDictionary(f => f.Name, StringComparer.Ordinal);
        if (!bodies.TryGetValue(entry, out var start) || start.Inputs.Length != 0) return null;
        var sites = new List<(Function Owner, MlirOperation Op, MlirOperation? Region, int Arm)>();
        var blocks = new Dictionary<(Function, int), MlirBlock>();
        foreach (var function in bodies.Values) Collect(function, function.Source.Blocks, null, -1);
        var allocations = sites.Where(site => site.Op.Name == "func.call" && Attribute(site.Op, "callee") == "__tsnet_object_throw_token").ToArray();
        if (allocations.Length != 1 || allocations[0].Region != null || allocations[0].Op.Results.Length != 1) return null;
        var token = (allocations[0].Owner, allocations[0].Op.Results[0].Id);

        var types = new Dictionary<(Function, int), MlirType>();
        foreach (var (key, block) in blocks)
        {
            foreach (var value in block.Arguments) types.Add((key.Item1, value.Id), value.Type);
            foreach (var value in block.Operations.SelectMany(op => op.Results)) types.Add((key.Item1, value.Id), value.Type);
        }
        var flow = new Dictionary<(Function Owner, int Id, string Field), HashSet<(Function Owner, int Id)>>();
        var delegates = new Dictionary<(Function, int), (Function Target, (Function, int)? Receiver)>();
        var edges = new HashSet<(int Site, Function Target)>();
        foreach (var (owner, op, _, _) in sites)
        {
            if (op.Name is "tsnet.clr_record_new" or "tsnet.local" or "tsnet.clr_delegate" ||
                op.Name == "func.call" && Attribute(op, "callee") is {} name &&
                    (RuntimeBinding(name, "CreateObjectToken") || RuntimeBinding(name, "Create")))
            {
                var origin = (owner, op.Results[0].Id);
                Origins(origin).Add(origin);
                if (op.Name == "tsnet.clr_delegate")
                {
                    if (Attribute(op, "callee") is not {} targetName || !bodies.TryGetValue(targetName, out var target)) return null;
                    delegates.Add(origin, (target, op.Operands.Length == 0 ? null : (owner, op.Operands[0])));
                }
            }
        }

        var reachable = new HashSet<Function> { start };
        bool changed;
        int rounds = 0;
        do
        {
            changed = false;
            for (int site = 0; site < sites.Count; site++)
            {
                var (owner, op, _, _) = sites[site];
                if (!reachable.Contains(owner)) continue;
                (Function, int) Operand(int index) => (owner, op.Operands[index]);
                (Function, int) Result() => (owner, op.Results[0].Id);
                bool ControlValues() => op.Results.Any(result => Track(result.Type)) || op.Operands.Any(id => Track(types[(owner, id)]));
                switch (op.Name)
                {
                    case "func.call":
                        if (Attribute(op, "callee") is not {} name) return null;
                        if (bodies.TryGetValue(name, out var callee)) Bind(callee, null, 0);
                        else if (ControlValues() && !RuntimeBinding(name, "CreateObjectToken") && !RuntimeBinding(name, "Create"))
                            return null;
                        break;
                    case "tsnet.clr_delegate_call":
                        foreach (var origin in Origins(Operand(0)).ToArray())
                        {
                            if (!delegates.TryGetValue(origin, out var target)) return null;
                            Bind(target.Target, target.Receiver, 1);
                        }
                        break;
                    case "tsnet.clr_record_write":
                        foreach (var record in Origins(Operand(0)).ToArray())
                            Copy(Origins(Operand(1)), Origins(record, Attribute(op, "field")!));
                        break;
                    case "tsnet.clr_record_read":
                        foreach (var record in Origins(Operand(0)).ToArray())
                            Copy(Origins(record, Attribute(op, "field")!), Origins(Result()));
                        break;
                    case "memref.store":
                        foreach (var slot in Origins(Operand(1)).ToArray())
                            Copy(Origins(Operand(0)), Origins(slot, "[]"));
                        break;
                    case "memref.load":
                        foreach (var slot in Origins(Operand(0)).ToArray())
                            Copy(Origins(slot, "[]"), Origins(Result()));
                        break;
                    case "tsnet.static_initialize":
                    case "tsnet.static_write":
                        Copy(Origins(Operand(0)), Origins((start, -2), Attribute(op, "slot")!));
                        break;
                    case "tsnet.static_read":
                        Copy(Origins((start, -2), Attribute(op, "slot")!), Origins(Result()));
                        break;
                    case "arith.select":
                        Copy(Origins(Operand(1)), Origins(Result()));
                        Copy(Origins(Operand(2)), Origins(Result()));
                        break;
                    case "func.return":
                        if (op.Operands.Length == 1) Copy(Origins(Operand(0)), Origins((owner, -1)));
                        break;
                    case "cf.br":
                    case "cf.cond_br":
                        foreach (var edge in op.Successors)
                        {
                            var destination = blocks[(owner, edge.Block)].Arguments;
                            if (destination.Length != edge.Arguments.Length) return null;
                            for (int index = 0; index < destination.Length; index++)
                                Copy(Origins((owner, edge.Arguments[index])), Origins((owner, destination[index].Id)));
                        }
                        break;
                    case "tsnet.try_finally":
                        return null; // A synchronous stop must preserve CLR exception unwinding through finalizers.
                    case "tsnet.try_catch":
                        if (op.Results.Any(result => Track(result.Type))) return null;
                        break;
                    case "tsnet.clr_delegate":
                    case "tsnet.clr_delegate_null":
                    case "tsnet.clr_delegate_present":
                    case "tsnet.clr_record_new":
                    case "tsnet.clr_record_missing":
                    case "tsnet.clr_record_equal":
                    case "tsnet.local":
                    case "tsnet.throw":
                        break;
                    default:
                        if (ControlValues()) return null;
                        break;
                }

                void Bind(Function callee, (Function, int)? receiver, int first)
                {
                    changed |= reachable.Add(callee);
                    edges.Add((site, callee));
                    var parameters = callee.Source.Blocks[0].Arguments;
                    int parameter = 0;
                    if (receiver is {} captured) Copy(Origins(captured), Origins((callee, parameters[parameter++].Id)));
                    for (int index = first; index < op.Operands.Length; index++)
                        Copy(Origins(Operand(index)), Origins((callee, parameters[parameter++].Id)));
                    if (op.Results.Length == 1) Copy(Origins((callee, -1)), Origins(Result()));
                }
            }
        }
        while (changed && ++rounds < 64);
        if (changed || sites.Select((value, index) => (value, index)).Any(site =>
            reachable.Contains(site.value.Owner) && site.value.Op.Name == "tsnet.clr_delegate_call" &&
            !edges.Any(edge => edge.Site == site.index))) return null;

        var handlers = sites.Where(site => reachable.Contains(site.Owner) && site.Op.Name == "tsnet.try_catch" &&
            site.Op.Operands.Length == 1 && Origins((site.Owner, site.Op.Operands[0])).Contains(token)).ToArray();
        if (handlers.Length != 1 || handlers[0].Region != null || handlers[0].Owner != token.Item1 ||
            Origins((handlers[0].Owner, handlers[0].Op.Operands[0])).Count != 1) return null;
        var handler = handlers[0];
        var throws = sites.Where(site => reachable.Contains(site.Owner) && site.Op.Name == "tsnet.throw" &&
            site.Op.Operands.Length == 1 && Origins((site.Owner, site.Op.Operands[0])).Contains(token)).ToArray();
        if (throws.Length == 0 || throws.Any(site => site.Region != null || site.Owner == handler.Owner || site.Owner.Source.Visibility != "private" ||
            Origins((site.Owner, site.Op.Operands[0])).Count != 1)) return null;
        var throwing = throws.Select(site => site.Owner).ToHashSet();
        var stops = new HashSet<Function>(throwing);
        var calls = new HashSet<MlirOperation>(ReferenceEqualityComparer.Instance);
        do
        {
            changed = false;
            foreach (var (index, target) in edges)
            {
                if (!stops.Contains(target)) continue;
                var site = sites[index];
                if (site.Owner == handler.Owner)
                {
                    if (!ReferenceEquals(site.Region, handler.Op) || site.Arm != 0) return null;
                }
                else
                {
                    if (site.Region != null || site.Owner == start) return null;
                    changed |= stops.Add(site.Owner);
                }
                calls.Add(site.Op);
            }
        }
        while (changed);
        if (!sites.Any(site => ReferenceEquals(site.Region, handler.Op) && calls.Contains(site.Op))) return null;
        foreach (var site in sites)
            foreach (var attribute in site.Op.Attributes)
            {
                if (attribute.Value is not { Kind: "symbol", Hex: { } hex } ||
                    !bodies.TryGetValue(Text(hex), out var target) || !stops.Contains(target)) continue;
                // An original wrapper factory left behind by inlining can still
                // create a transit delegate. It cannot manufacture our private
                // throwing closures or receive a branch token from the entry.
                bool transitDelegate = site.Op.Name == "tsnet.clr_delegate" && !throwing.Contains(target);
                if ((!reachable.Contains(site.Owner) && !transitDelegate) ||
                    site.Op.Name is not ("func.call" or "tsnet.clr_delegate") ||
                    Text(attribute.NameHex) != "callee") return null;
            }
        foreach (var origin in Origins((handler.Owner, -1)).Concat(Origins((start, -1)))
            .Concat(flow.Where(entry => entry.Key.Id == -2).SelectMany(entry => entry.Value)))
            if (ContainsStop(origin, [])) return null;
        return new(handler.Op, new HashSet<MlirOperation>(throws.Select(site => site.Op), ReferenceEqualityComparer.Instance), calls);

        bool ContainsStop((Function, int) origin, HashSet<(Function, int)> visited)
        {
            if (!visited.Add(origin)) return false;
            if (origin == token) return true;
            if (delegates.TryGetValue(origin, out var target) && (stops.Contains(target.Target) ||
                target.Receiver is {} receiver && flow.TryGetValue((receiver.Item1, receiver.Item2, ""), out var captures) &&
                captures.Any(child => ContainsStop(child, visited)))) return true;
            return flow.Where(entry => (entry.Key.Owner, entry.Key.Id) == origin)
                .SelectMany(entry => entry.Value).Any(child => ContainsStop(child, visited));
        }
        HashSet<(Function, int)> Origins((Function Owner, int Id) key, string field = "")
        {
            if (!flow.TryGetValue((key.Owner, key.Id, field), out var value))
                flow.Add((key.Owner, key.Id, field), value = []);
            return value;
        }
        void Copy(HashSet<(Function, int)> from, HashSet<(Function, int)> to)
        {
            foreach (var origin in from) changed |= to.Add(origin);
        }
        void Collect(Function owner, IEnumerable<MlirBlock> region, MlirOperation? parent, int arm)
        {
            foreach (var block in region)
            {
                blocks.Add((owner, block.Id), block);
                foreach (var op in block.Operations)
                {
                    sites.Add((owner, op, parent, arm));
                    for (int index = 0; index < op.Regions.Length; index++)
                        Collect(owner, op.Regions[index].Blocks, op, index);
                }
            }
        }
        static bool Track(MlirType type) => type.Kind is "error" or "clr_record" or "clr_delegate" ||
            type.Element is {} element && Track(element);
        static string? Attribute(MlirOperation op, string name) =>
            op.Attributes.FirstOrDefault(attribute => Text(attribute.NameHex) == name)?.Value.Hex is {} value ? Text(value) : null;
    }
}
