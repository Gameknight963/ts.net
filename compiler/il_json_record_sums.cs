namespace Tsnet.Compiler;

internal sealed record JsonRecordSum(int Source, int Count, int Passes, int Method, int Site);

internal sealed partial class IlBackend
{
    internal int record_sum_site_type, record_sum_constructor, record_sum_call;
    internal int record_sum_owner, record_sum_initializer;
}

internal static partial class CompilerFunctions
{
    static JsonRecordSum il_prepare_record_sum(int entry, int program, Compiler c, IlBackend b)
    {
        Node function = get_node(entry, c);
        if (function.symbol == 0 || function.left == 0 || function.right != 0 || function.fourth != 0 ||
            function.internal_continuation || get_type(function.type, c).kind != TypeKind.Number ||
            b.function_contexts.at(function.symbol) != 0 || il_owns_context(entry, c, b)) return null;
        var parameters = new List<int>();
        var parameterSymbols = new HashSet<int>();
        for (int p = function.children; p != 0; p = get_node(p, c).next)
        {
            Node parameter = get_node(p, c);
            if (parameter.kind != NodeKind.Variable || parameter.symbol == 0 || parameter.constant ||
                parameter.left != 0 || parameter.right != 0 || parameter.third != 0 || parameter.fourth != 0) return null;
            parameters.Add(b.type(parameter.type, c));
            parameterSymbols.Add(parameter.symbol);
        }
        Node body = get_node(function.left, c);
        if (body.kind != NodeKind.Block || body.children == 0) return null;
        Node total = get_node(body.children, c);
        if (total.kind != NodeKind.Variable || total.symbol == 0 || !Zero(total.left) || total.next == 0 ||
            get_type(total.type, c).kind != TypeKind.Number || b.global_fields.at(total.symbol) != 0 ||
            b.capture_fields.at(total.symbol) != 0) return null;
        int loopEntry = total.next;
        Node loop = get_node(loopEntry, c);
        if (loop.kind != NodeKind.For || loop.next == 0) return null;
        Node returned = get_node(loop.next, c);
        if (returned.kind != NodeKind.Return || returned.next != 0 || returned.left == 0 ||
            get_node(returned.left, c).kind != NodeKind.Name || get_node(returned.left, c).symbol != total.symbol) return null;
        int passes = 1;
        int inner = Single(loop.fourth);
        if (get_node(inner, c).kind == NodeKind.For)
        {
            if (!Counter(loopEntry, out _, out int passBound) || !Integer(passBound, 1, 1024, out passes)) return null;
            loopEntry = inner;
            loop = get_node(loopEntry, c);
        }
        if (!Counter(loopEntry, out int counter, out int bound)) return null;
        int statement = loop.fourth;
        if (get_node(statement, c).kind == NodeKind.Block) statement = get_node(statement, c).children;
        if (statement == 0) return null;
        int alias = 0, aliasValue = 0;
        Node current = get_node(statement, c);
        if (current.kind == NodeKind.Variable)
        {
            if (current.symbol == 0 || current.left == 0 || current.next == 0 ||
                get_type(current.type, c).kind is not (TypeKind.Any or TypeKind.Unknown) ||
                b.capture_fields.at(current.symbol) != 0 || b.global_fields.at(current.symbol) != 0) return null;
            alias = current.symbol; aliasValue = current.left;
            statement = current.next; current = get_node(statement, c);
        }
        if (current.kind != NodeKind.Expression || current.next != 0 || current.left == 0) return null;
        Node assignment = get_node(current.left, c);
        if (assignment.kind != NodeKind.Assign || assignment.left == 0 || assignment.right == 0 ||
            !is_text(get_token(assignment.token, c).text, text_add_assign, c) ||
            get_node(assignment.left, c).kind != NodeKind.Name || get_node(assignment.left, c).symbol != total.symbol) return null;
        int source = 0;
        var names = new List<int>();
        if (!Addition(assignment.right) || names.Count == 0 || names.Count > 16 ||
            aliasValue != 0 && !Element(aliasValue)) return null;
        Node array = get_node(source, c);
        if (array.symbol == 0 || array.symbol == total.symbol || array.symbol == counter || array.symbol == alias ||
            get_symbol(array.symbol, c).function != 0 || b.capture_fields.at(array.symbol) != 0 ||
            get_type(get_symbol(array.symbol, c).type, c).kind is not (TypeKind.Any or TypeKind.Unknown or TypeKind.Array) ||
            !parameterSymbols.Contains(array.symbol) && b.global_fields.at(array.symbol) == 0 || b.raw_slot(array.symbol) != 0) return null;
        int count;
        Node limit = get_node(bound, c);
        if (limit.kind == NodeKind.Property && limit.fourth == 0 && is_text(limit.name, text_length, c) &&
            get_node(limit.left, c).kind == NodeKind.Name && get_node(limit.left, c).symbol == array.symbol) count = -1;
        else if (!Integer(bound, 32, int.MaxValue, out count)) return null;

        il_record_sum_runtime(b);
        int method = b.plan.method(5, program, 0x91, -10, parameters.ToArray(), numbered_name('J', entry).view());
        int site = b.plan.field(b.record_sum_owner, 0x33, b.record_sum_site_type, numbered_name('s', entry).view());
        int initialize = b.record_sum_initializer;
        void Emit(int op, int value = 0) => b.plan.instruction(initialize, op, value);
        Emit(0x20, names.Count); Emit(0x8d, b.RuntimeToken(RuntimeMember.ObjectType));
        for (int i = 0; i < names.Count; i++)
        {
            Emit(0x25); Emit(0x20, i);
            Vector<byte> text = new();
            for (int n = 0; n < text_size(names[i], c); n++) text.push(text_byte(names[i], n, c));
            b.plan.raw_string(initialize, text.view()); Emit(0xa2);
        }
        Emit(0x73, b.record_sum_constructor); Emit(0x80, site);
        return new(source, count, passes, method, site);

        int Single(int item)
        {
            Node node = get_node(item, c);
            return node.kind == NodeKind.Block && node.children != 0 && get_node(node.children, c).next == 0 ? node.children : item;
        }
        bool Zero(int item) => item != 0 && get_node(item, c).kind == NodeKind.Number &&
            BitConverter.DoubleToInt64Bits(number(get_token(get_node(item, c).token, c).text, c)) == 0;
        bool Integer(int item, int minimum, int maximum, out int value)
        {
            value = 0; Node node = get_node(item, c);
            if (item == 0 || node.kind != NodeKind.Number || get_type(node.type, c).kind != TypeKind.Number) return false;
            double numberValue = number(get_token(node.token, c).text, c);
            if (!double.IsFinite(numberValue) || numberValue < minimum || numberValue > maximum || numberValue != Math.Truncate(numberValue)) return false;
            value = (int)numberValue; return true;
        }
        bool Counter(int item, out int symbol, out int limitNode)
        {
            symbol = limitNode = 0; Node candidate = get_node(item, c);
            if (candidate.kind != NodeKind.For || candidate.right == 0 || candidate.third == 0 || candidate.fourth == 0) return false;
            int bindingEntry = il_loop_binding(item, c);
            if (bindingEntry == 0) return false;
            Node binding = get_node(bindingEntry, c), condition = get_node(candidate.right, c), update = get_node(candidate.third, c);
            if (binding.kind != NodeKind.Variable || binding.symbol == 0 || !Zero(binding.left) ||
                get_type(binding.type, c).kind != TypeKind.Number || b.global_fields.at(binding.symbol) != 0 || b.capture_fields.at(binding.symbol) != 0 ||
                condition.kind != NodeKind.Binary || condition.left == 0 || condition.right == 0 ||
                !is_text(get_token(condition.token, c).text, text_less, c) || get_node(condition.left, c).kind != NodeKind.Name ||
                get_node(condition.left, c).symbol != binding.symbol || update.kind != NodeKind.Update || update.left == 0 ||
                !is_text(get_token(update.token, c).text, text_increment, c) || get_node(update.left, c).kind != NodeKind.Name ||
                get_node(update.left, c).symbol != binding.symbol) return false;
            symbol = binding.symbol; limitNode = condition.right; return true;
        }
        bool Element(int item)
        {
            Node node = get_node(item, c);
            if (node.kind != NodeKind.Index || node.fourth != 0 || node.left == 0 || node.right == 0 ||
                get_type(node.type, c).kind is not (TypeKind.Any or TypeKind.Unknown) ||
                get_node(node.left, c).kind != NodeKind.Name || get_node(node.right, c).kind != NodeKind.Name ||
                get_node(node.right, c).symbol != counter) return false;
            if (source == 0) source = node.left;
            return get_node(source, c).symbol == get_node(node.left, c).symbol;
        }
        bool Field(int item)
        {
            Node node = get_node(item, c);
            if (node.kind == NodeKind.Assert && get_type(node.type, c).kind is TypeKind.Number or TypeKind.Any or TypeKind.Unknown) return Field(node.left);
            if (node.kind != NodeKind.Property || node.fourth != 0 || node.left == 0 || node.name == 0) return false;
            int receiver = node.left;
            if (get_node(receiver, c).kind == NodeKind.Name && get_node(receiver, c).symbol == alias) receiver = aliasValue;
            if (!Element(receiver)) return false;
            names.Add(node.name); return names.Count <= 16;
        }
        bool Addition(int item)
        {
            Node node = get_node(item, c);
            if (node.kind == NodeKind.Binary && node.left != 0 && node.right != 0 &&
                is_text(get_token(node.token, c).text, text_plus, c)) return Addition(node.left) && Field(node.right);
            return Field(item);
        }
    }

    static void il_record_sum_runtime(IlBackend b)
    {
        if (b.record_sum_site_type != 0) return;
        b.record_sum_site_type = b.plan.reference("Tsnet.Runtime", "", "JsNumericRecordSumSite");
        b.record_sum_constructor = b.plan.method1(6, b.record_sum_site_type, 1, -1, -7, ".ctor");
        b.record_sum_call = b.plan.method(6, b.RuntimeToken(RuntimeMember.JsType), 0, -10,
            [b.record_sum_site_type, -5, -6, -6], "TryNumericRecordSum");
        b.record_sum_owner = b.plan.type("NumericRecordLoops", b.RuntimeToken(RuntimeMember.ObjectType), 0x100180);
        b.record_sum_initializer = b.plan.method0(5, b.record_sum_owner, 0x1891, -1, ".cctor");
    }

    static void il_record_sum_wrapper(JsonRecordSum sum, int entry, int original, Compiler c, IlBackend b)
    {
        Node function = get_node(entry, c);
        b.begin(original);
        Token location = get_token(get_node(sum.Source, c).token, c);
        if (location.file != 0 && location.line > 0)
        {
            Vector<byte> file = new();
            for (int i = 0; i < text_size(location.file, c); i++) file.push(text_byte(location.file, i, c));
            b.plan.source_point(b.method, file.view(), location.line, Math.Clamp(location.column, 1, 65534));
        }
        int result = b.local(-10), fallback = b.label();
        b.emit(0x7e, sum.Site); il_boxed(sum.Source, c, b);
        b.emit(0x20, sum.Count); b.emit(0x20, sum.Passes); b.emit(0x28, b.record_sum_call); b.emit(0xfe0e, result);
        b.emit(0xfe0c, result); b.call(RuntimeMember.NumberHasValue); b.emit(0x39, fallback);
        b.emit(0xfe0c, result); b.op(0x2a);
        b.mark(fallback);
        int index = 0;
        for (int parameter = function.children; parameter != 0; parameter = get_node(parameter, c).next) b.emit(0xfe09, index++);
        b.emit(0x28, sum.Method); b.op(0x2a);
    }
}
