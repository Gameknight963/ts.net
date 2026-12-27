namespace Tsnet.Mlir;

public sealed class MlirTypedRejectionException(string message) : Exception(message)
{
    internal string? FunctionName { get; init; }
}

internal static partial class MlirAssemblyEmitter
{
    static Function[] ValidateTypedCode(Function[] functions, Dictionary<string, Function> byName,
        IReadOnlyDictionary<string, MlirExternalBinding>? bindings, bool useRuntimeEntry,
        IReadOnlyDictionary<string, MlirType> classLayouts, IReadOnlyDictionary<string, MlirType> classListBases,
        IReadOnlyList<MlirClrType>? importedTypes, IReadOnlyDictionary<string, MlirMethodExport>? exports)
    {
        if (useRuntimeEntry) throw new MlirTypedRejectionException("Dynamic code is disabled. The JavaScript runtime entry is unavailable.");

        var externals = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (name, layout) in classLayouts) CheckType(layout, name, null);
        foreach (var (name, listBase) in classListBases) CheckType(listBase, name, null);
        foreach (var function in functions)
        {
            if (function.Source.Blocks.IsEmpty) continue;
            var valueTypes = new Dictionary<int, MlirType>();
            CollectTypes(function.Source.Blocks, valueTypes);
            CheckBlocks(function.Source.Blocks, function.Name, valueTypes);
            foreach (var type in function.Source.Inputs) CheckType(type, function.Name, null);
            foreach (var type in function.Source.Outputs) CheckType(type, function.Name, null);
        }
        return functions.Where(f => !f.Source.Blocks.IsEmpty || externals.Contains(f.Name)).ToArray();

        void CollectTypes(IEnumerable<MlirBlock> blocks, Dictionary<int, MlirType> valueTypes)
        {
            foreach (var block in blocks)
            {
                foreach (var argument in block.Arguments) valueTypes.Add(argument.Id, argument.Type);
                foreach (var operation in block.Operations)
                {
                    foreach (var result in operation.Results) valueTypes.Add(result.Id, result.Type);
                    foreach (var region in operation.Regions) CollectTypes(region.Blocks, valueTypes);
                }
            }
        }

        void CheckBlocks(IEnumerable<MlirBlock> blocks, string function, Dictionary<int, MlirType> valueTypes)
        {
            foreach (var block in blocks)
            {
                foreach (var operation in block.Operations)
                {
                    if (operation.Name == "func.call")
                    {
                        var targetName = operation.Attributes.Single(a => Text(a.NameHex) == "callee").Value;
                        var target = byName[Text(targetName.Hex)];
                        if (target.Source.Blocks.IsEmpty && externals.Add(target.Name) &&
                            (bindings == null || !bindings.TryGetValue(target.Name, out var binding) ||
                             !IsTypedExternal(target, binding)))
                            throw Disabled(function, operation.Source, $"runtime call '{target.Name}'");
                    }
                    else if (operation.Name == "builtin.unrealized_conversion_cast")
                    {
                        if (operation.Operands.Length != 1 || operation.Results.Length != 1 ||
                            !valueTypes.TryGetValue(operation.Operands[0], out var inputType) ||
                            !ValidStorageConversion(Type(inputType), Type(operation.Results[0].Type), importedTypes,
                                exports?.GetValueOrDefault(function)?.Bounds))
                            throw Disabled(function, operation.Source, "unsupported typed conversion");
                    }
                    else if (operation.Name == "tsnet.throw")
                    {
                        if (operation.Operands.Length > 2)
                            throw Disabled(function, operation.Source, "throwing a dynamic value");
                    }
                    else if (!IsTypedOperation(operation.Name))
                        throw Disabled(function, operation.Source, $"operation '{operation.Name}'");

                    if (operation.Name != "builtin.unrealized_conversion_cast")
                        foreach (var result in operation.Results) CheckType(result.Type, function, operation.Source);
                    foreach (var region in operation.Regions) CheckBlocks(region.Blocks, function, valueTypes);
                }
                foreach (var argument in block.Arguments) CheckType(argument.Type, function, null);
            }
        }

        void CheckType(MlirType type, string function, MlirSourceLocation? source) =>
            CheckTypedStorage(type, function, source, classLayouts);
    }

    static bool IsTypedOperation(string name) =>
        name == "builtin.unrealized_conversion_cast" ||
        name.StartsWith("arith.", StringComparison.Ordinal) ||
        name.StartsWith("cf.", StringComparison.Ordinal) ||
        name.StartsWith("memref.", StringComparison.Ordinal) ||
        name is "func.return" or "ub.poison" or "poc.string" or "tsnet.local" or "tsnet.try_catch" or "tsnet.leave_protected" or
            "tsnet.try_finally" or "tsnet.end_finally" or
            "tsnet.string_constant" or "tsnet.string_equal" or "tsnet.string_compare" or "tsnet.string_length" or
            "tsnet.proven_string" or "tsnet.proven_number" or "tsnet.number_pack" or "tsnet.number_payload" or "tsnet.number_defined" or
            "tsnet.boolean_pack" or "tsnet.boolean_payload" or "tsnet.boolean_defined" or
            "tsnet.string_pack" or "tsnet.string_payload" or "tsnet.string_defined" or
            "tsnet.clr_record_new" or "tsnet.clr_record_missing" or "tsnet.clr_record_equal" or
            "tsnet.clr_record_read" or "tsnet.clr_record_write" or "tsnet.error_new" or "tsnet.error_base" or
            "tsnet.record_list_result_pack" or "tsnet.record_list_result_list" or "tsnet.record_list_result_flag" or
            "tsnet.clr_record_map_new" or "tsnet.clr_record_map_read" or "tsnet.clr_record_map_write" or "tsnet.clr_record_map_keys" or
            "tsnet.clr_weak_map_new" or "tsnet.clr_weak_map_call" or
            "tsnet.clr_list_new" or "tsnet.clr_list_upcast" or "tsnet.clr_list_append" or "tsnet.clr_list_read" or "tsnet.clr_list_write" or "tsnet.clr_list_index_of" or
            "tsnet.clr_list_count" or "tsnet.clr_list_copy" or "tsnet.clr_list_sort" or "tsnet.clr_list_reverse" or
            "tsnet.clr_list_remove_last" or
            "tsnet.clr_number_delegate" or "tsnet.clr_number_delegate_call" or "tsnet.clr_number_resolve" or
            "tsnet.clr_delegate" or "tsnet.clr_delegate_call" or "tsnet.clr_delegate_null" or "tsnet.clr_delegate_present" or
            "tsnet.static_reset" or "tsnet.static_mark" or "tsnet.static_check" or
            "tsnet.static_initialize" or "tsnet.static_read" or "tsnet.static_write";

    static void CheckTypedStorage(MlirType type, string function, MlirSourceLocation? source,
        IReadOnlyDictionary<string, MlirType> classLayouts)
    {
        if (type.Kind == "clr_class" && (classLayouts.ContainsKey(Text(type.DataHex)) || Type(type).Kind is Kind.ImportedClass or Kind.ImportedStruct or Kind.ImportedEnum or Kind.MethodParameter or Kind.TypeParameter or Kind.Pointer or Kind.NativeInt or Kind.NativeUInt)) return;
        if (type.Kind is "memref" or "clr_array_ref" or "clr_list" or "clr_weak_map" && type.Element is {} element)
        {
            CheckTypedStorage(element, function, source, classLayouts);
            return;
        }
        if (type.Kind is "clr_record" or "clr_record_list" or "record_list_result" or "clr_record_map" or "clr_numeric_record_map" or "clr_ordered_record_map")
        {
            foreach (var field in type.Fields)
                if (field.Type.Kind is not ("clr_record_self" or "clr_record_self_list" or "clr_record_self_ordered_map"))
                    CheckTypedStorage(field.Type, function, source, classLayouts);
            return;
        }
        if (type.Kind == "error")
        {
            if (type.Fields.Any(field => field.Type.Kind is not ("number" or "optional_boolean" or "optional_string")))
                throw Disabled(function, source, "an Error field without typed scalar storage");
            return;
        }
        if (type.Kind == "clr_delegate")
        {
            foreach (var part in type.Inputs.Concat(type.Outputs)) CheckTypedStorage(part, function, source, classLayouts);
            return;
        }
        if (type.Kind is "f32" or "f64" or "integer" or "index" or "string" or "null" or "value" or "number" or "optional_boolean" or "uint8_array" or "byte_record" or "byte_view" or "uint16_view" or "text_decoder" or "uint16_array" or "int32_array" or "uint32_array" or "numeric_array" or "bit_array" or
            "clr_number_delegate" or "clr_number_delegate_list" or "clr_number_unary_delegate" or "clr_number_promise" or
            "clr_number_resolver" or "clr_number_executor" or "clr_number_promise_list" or "clr_string_array_list" or
            "clr_number_array_promise" or "clr_number_array_delegate" or "numeric_map" or "numeric_set" or "regexp" or "regexp_array" or "regexp_match" or "string_or_regexp" or "string_or_byte_view" or "primitive_value" or "string_array" or "number_string_array" or "optional_string" ||
            type.Kind == "opaque" && (Text(type.NamespaceHex) == "poc" && Text(type.DataHex) == "string" ||
                Text(type.NamespaceHex) == "clr" && Type(type).Kind is Kind.MethodParameter or Kind.TypeParameter))
            return;
        throw Disabled(function, source, $"storage type '{type.Kind}'");
    }

    static bool IsNullSignature(Function function) =>
        function.Inputs.Length == 0 && function.Output.Kind is Kind.Null or Kind.String or Kind.ImportedClass;

    static bool IsTypedExternal(Function function, MlirExternalBinding binding)
    {
        if (binding.ClrCall is {} call) return MatchesClrCall(function, call);
        if (binding.Pointer != PointerOperation.None) return MatchesPointerOperation(function, binding.Pointer);
        if (binding.DivisionOpcode != 0)
            return Signature(Kind.Int32, Kind.Int32, Kind.Int32) || Signature(Kind.Int64, Kind.Int64, Kind.Int64);
        if (binding is { Assembly: "Tsnet.Runtime", Namespace: "", Type: "Js", Method: "GetUndefined" })
            return Signature(Kind.Value);
        if (binding == NullBinding) return IsNullSignature(function);
        if (binding is { Assembly: "System.Runtime", Namespace: "System", Type: "String", Method: "IsNullOrEmpty" })
            return Signature(Kind.Boolean, Kind.String);
        if (binding is { Assembly: "Tsnet.Runtime", Namespace: "", Type: "TypedError" })
            return binding.Method switch
            {
                "IsPresent" => Signature(Kind.Boolean, Kind.Error),
                "Create" => Signature(Kind.Error, Kind.String, Kind.Boolean, Kind.Int32),
                "CreateObjectToken" or "CreateBranchStopToken" or "TakePendingStop" => Signature(Kind.Error),
                "ReadMessage" or "ReadName" => Signature(Kind.String, Kind.Error),
                "Equal" => Signature(Kind.Boolean, Kind.Error, Kind.Error),
                "IsInstanceOf" => Signature(Kind.Boolean, Kind.Error, Kind.Int32),
                "SignalStop" => Signature(Kind.Void, Kind.Error),
                "HasPendingStop" => Signature(Kind.Boolean),
                _ => false
            };
        if (binding is { Assembly: "Tsnet.Runtime", Namespace: "", Type: "StringOrByteView" })
            return binding.Method switch
            {
                "FromString" => Signature(Kind.StringOrByteView, Kind.OptionalString),
                "FromBytes" => Signature(Kind.StringOrByteView, Kind.ByteView),
                "AsBytes" => Signature(Kind.ByteView, Kind.StringOrByteView),
                "TypeOf" => Signature(Kind.String, Kind.StringOrByteView),
                "IsTruthy" => Signature(Kind.Boolean, Kind.StringOrByteView),
                "EqualsString" => Signature(Kind.Boolean, Kind.StringOrByteView, Kind.OptionalString),
                "Length" => Signature(Kind.Double, Kind.StringOrByteView),
                "ShortCircuitValue" => Signature(Kind.PrimitiveValue, Kind.StringOrByteView),
                _ => false
            };
        if (binding is { Assembly: "Tsnet.Runtime", Namespace: "", Type: "PrimitiveValue" })
            return binding.Method switch
            {
                "Undefined" or "Null" => Signature(Kind.PrimitiveValue),
                "Number" => Signature(Kind.PrimitiveValue, Kind.Number),
                "String" => Signature(Kind.PrimitiveValue, Kind.OptionalString),
                "Boolean" => Signature(Kind.PrimitiveValue, Kind.OptionalBoolean),
                "TypeOf" or "ConsoleText" or "AsString" or "NonStringKeyText" => Signature(Kind.String, Kind.PrimitiveValue),
                "AsNumber" or "ToNumber" or "NonStringNumber" or "NumericKey" => Signature(Kind.Double, Kind.PrimitiveValue),
                "AsBoolean" or "IsString" or "IsNumber" or "IsBoolean" or "IsNull" or "IsUndefined" or "IsTruthy" => Signature(Kind.Boolean, Kind.PrimitiveValue),
                "StrictEquals" or "LooseEquals" => Signature(Kind.Boolean, Kind.PrimitiveValue, Kind.PrimitiveValue),
                _ => false
            };
        if (binding is { Assembly: "Tsnet.Runtime", Namespace: "", Type: "TypedByteRecord" })
            return binding.Method switch
            {
                "Create" or "CreateEnumerable" => Signature(Kind.ByteRecord),
                "Keys" or "KeysForIn" => Signature(Kind.StringArray, Kind.ByteRecord),
                "Get" => Signature(Kind.ByteView, Kind.ByteRecord, Kind.String),
                "Set" => Signature(Kind.Void, Kind.ByteRecord, Kind.String, Kind.ByteView),
                _ => false
            };
        if (binding is { Assembly: "Tsnet.Runtime", Namespace: "", Type: "TypedError" })
            return binding.Method switch
            {
                "IsPresent" => Signature(Kind.Boolean, Kind.Error),
                "Create" => Signature(Kind.Error, Kind.String, Kind.Boolean),
                "CreateObjectToken" => Signature(Kind.Error),
                "ReadMessage" => Signature(Kind.String, Kind.Error),
                "Equal" => Signature(Kind.Boolean, Kind.Error, Kind.Error),
                _ => false
            };
        if (binding is { Assembly: "Tsnet.Runtime", Namespace: "", Type: "TypedTextDecoder" })
            return binding.Method switch
            {
                "CreateUtf8" => Signature(Kind.TextDecoder),
                "DecodeBytes" => Signature(Kind.String, Kind.TextDecoder, Kind.ByteReadBuffer, Kind.Boolean),
                "DecodeView" => Signature(Kind.String, Kind.TextDecoder, Kind.ByteView, Kind.Boolean),
                "DecodeEmpty" => Signature(Kind.String, Kind.TextDecoder, Kind.Boolean),
                _ => false
            };
        if (binding is { Assembly: "Tsnet.Runtime", Namespace: "", Type: "TypedRegExp" })
            return binding.Method switch
            {
                "Create" => Signature(Kind.RegExp, Kind.String, Kind.String),
                "SharedPlainLiteral" => Signature(Kind.RegExp, Kind.String),
                "Present" => Signature(Kind.Boolean, Kind.RegExp),
                "Source" => Signature(Kind.String, Kind.RegExp),
                "ReadLastIndex" => Signature(Kind.Number, Kind.RegExp),
                "WriteLastIndex" => Signature(Kind.Void, Kind.RegExp, Kind.Number),
                "Test" => Signature(Kind.Boolean, Kind.RegExp, Kind.String),
                "TestUnavailable" => Signature(Kind.Boolean),
                "Exec" => Signature(Kind.RegExpMatch, Kind.RegExp, Kind.String),
                "GlobalMatch" => Signature(Kind.StringArray, Kind.RegExp, Kind.String),
                "Search" => Signature(Kind.Double, Kind.RegExp, Kind.String),
                "Split" or "SplitWithWholeCapture" => Signature(Kind.StringArray, Kind.String, Kind.RegExp, Kind.Number),
                "SplitFirstMatch" => Signature(Kind.RegExpMatch, Kind.String, Kind.RegExp),
                "Replace" => Signature(Kind.String, Kind.String, Kind.RegExp, Kind.String),
                "ReplaceGlobalLiteral" => Signature(Kind.String, Kind.String, Kind.String, Kind.String),
                "ReplaceWithCallback" => function.Output == new Storage(Kind.String) &&
                    function.Inputs.SequenceEqual([
                        new Storage(Kind.String), new Storage(Kind.RegExp),
                        new Storage(Kind.ClrDelegate, Signature: new([new Storage(Kind.OptionalString)], new Storage(Kind.OptionalString)))
                    ]),
                "ReplaceWithOffset" => function.Output == new Storage(Kind.String) &&
                    function.Inputs.SequenceEqual([
                        new Storage(Kind.String), new Storage(Kind.RegExp),
                        new Storage(Kind.ClrDelegate, Signature: new([new Storage(Kind.OptionalString), new Storage(Kind.Number)], new Storage(Kind.OptionalString)))
                    ]),
                "ReplaceWithOffsetAndInput" => function.Output == new Storage(Kind.String) &&
                    function.Inputs.SequenceEqual([
                        new Storage(Kind.String), new Storage(Kind.RegExp),
                        new Storage(Kind.ClrDelegate, Signature: new([new Storage(Kind.OptionalString), new Storage(Kind.Number), new Storage(Kind.OptionalString)], new Storage(Kind.OptionalString)))
                    ]),
                _ => false
            };
        if (binding is { Assembly: "Tsnet.Runtime", Namespace: "", Type: "TypedRegExpArray" })
            return binding.Method switch
            {
                "Create" => Signature(Kind.RegExpArray, Kind.Int32),
                "Length" => Signature(Kind.Double, Kind.RegExpArray),
                "Read" => Signature(Kind.RegExp, Kind.RegExpArray, Kind.Number),
                "Write" => Signature(Kind.Void, Kind.RegExpArray, Kind.Number, Kind.RegExp),
                _ => false
            };
        if (binding is { Assembly: "Tsnet.Runtime", Namespace: "", Type: "TypedRegExpMatch" })
            return binding.Method switch
            {
                "Missing" => Signature(Kind.RegExpMatch),
                "SplitCapture" => Signature(Kind.OptionalString, Kind.RegExpMatch, Kind.Double),
                "Present" => Signature(Kind.Boolean, Kind.RegExpMatch),
                "RequireIterable" => Signature(Kind.Void, Kind.RegExpMatch),
                "RequireWholeCaptureWrite" => Signature(Kind.Void, Kind.RegExpMatch),
                "RequireCaptureWrite" => Signature(Kind.Void, Kind.RegExpMatch, Kind.Double),
                "Length" or "Index" => Signature(Kind.Double, Kind.RegExpMatch),
                "Input" => Signature(Kind.String, Kind.RegExpMatch),
                "Capture" => Signature(Kind.OptionalString, Kind.RegExpMatch, Kind.Number),
                "CaptureLength" => Signature(Kind.Double, Kind.RegExpMatch, Kind.Number),
                _ => false
            };
        if (binding is { Assembly: "Tsnet.Runtime", Namespace: "", Type: "StringOrRegExp" })
            return binding.Method switch
            {
                "FromString" => Signature(Kind.StringOrRegExp, Kind.String),
                "FromRegExp" => Signature(Kind.StringOrRegExp, Kind.RegExp),
                "TypeOf" or "AsString" => Signature(Kind.String, Kind.StringOrRegExp),
                "AsRegExp" => Signature(Kind.RegExp, Kind.StringOrRegExp),
                "Split" => Signature(Kind.StringArray, Kind.String, Kind.StringOrRegExp, Kind.Number),
                "Replace" => Signature(Kind.String, Kind.String, Kind.StringOrRegExp, Kind.String),
                _ => false
            };
        if (binding is { Assembly: "System.Runtime", Namespace: "System", Type: "Convert", Method: "FromHexString" })
            return Signature(Kind.ByteReadBuffer, Kind.String);
        if (binding is { Assembly: "System.Runtime", Namespace: "System", Type: "String", Method: "Concat" })
            return Signature(Kind.String, Kind.String, Kind.String);
        if (binding is { Assembly: "System.Runtime", Namespace: "System", Type: "Math", Method: "Min" or "Max" })
            return Signature(Kind.Double, Kind.Double, Kind.Double);
        if (binding is { Assembly: "System.Runtime", Namespace: "System", Type: "Math", Method: "Ceiling" or "Floor" or "Log" })
            return Signature(Kind.Double, Kind.Double);
        if (binding is { Assembly: "System.Runtime", Namespace: "System", Type: "Double", Method: "IsNaN" or "IsFinite" or "IsInteger" })
            return Signature(Kind.Boolean, Kind.Double);
        if (binding is { Assembly: "System.Runtime", Namespace: "System", Type: "String", Method: "Join" })
            return function.Output == new Storage(Kind.String) &&
                function.Inputs.SequenceEqual([new Storage(Kind.String), new Storage(Kind.Array, Element: Kind.String)]);
        if (binding is { Assembly: "Tsnet.Runtime", Namespace: "", Type: "TypedNumberArray" })
            return binding.Method switch
            {
                "Create" => Signature(Kind.NumericArray, Kind.Number),
                "Missing" => Signature(Kind.NumericArray),
                "IsMissing" => Signature(Kind.Boolean, Kind.NumericArray),
                "FromBytes" => Signature(Kind.NumericArray, Kind.ByteReadBuffer),
                "FromByteView" => Signature(Kind.NumericArray, Kind.ByteView),
                "Length" => Signature(Kind.Double, Kind.NumericArray),
                "CallStoredClosure" => Signature(Kind.Double, Kind.NumericArray, Kind.Number),
                "SumStoredClosures" => Signature(Kind.Number, Kind.NumericArray, Kind.Number),
                "Read" => Signature(Kind.Number, Kind.NumericArray, Kind.Number),
                "ReadBits" => Signature(Kind.Int32, Kind.NumericArray, Kind.Number),
                "ReadBitsAt" => Signature(Kind.Int32, Kind.NumericArray, Kind.Int32),
                "Write" => Signature(Kind.Void, Kind.NumericArray, Kind.Number, Kind.Number),
                "TryGetDenseWriteBuffer" => function.Output == new Storage(Kind.Array, Element: Kind.Double) &&
                    function.Inputs.SequenceEqual([new Storage(Kind.NumericArray), new Storage(Kind.Int32)]),
                "Fill" => Signature(Kind.NumericArray, Kind.NumericArray, Kind.Number),
                "Push" => Signature(Kind.Double, Kind.NumericArray, Kind.Number),
                "Pop" => Signature(Kind.Number, Kind.NumericArray),
                "Join" => Signature(Kind.String, Kind.NumericArray, Kind.String),
                "IndexOf" => Signature(Kind.Double, Kind.NumericArray, Kind.Number, Kind.Number),
                "CopyWithin" => Signature(Kind.NumericArray, Kind.NumericArray, Kind.Number, Kind.Number, Kind.Number),
                "CheckPushLength" => Signature(Kind.Double, Kind.Double),
                _ => false
            };
        if (binding is { Assembly: "Tsnet.Runtime", Namespace: "", Type: "TypedBitArray" })
            return binding.Method switch
            {
                "Create" => Signature(Kind.BitArray),
                "Length" => Signature(Kind.Double, Kind.BitArray),
                "ReadBits" => Signature(Kind.Int32, Kind.BitArray, Kind.Number),
                "ReadBitsAt" => Signature(Kind.Int32, Kind.BitArray, Kind.Int32),
                "WriteBits" => Signature(Kind.Void, Kind.BitArray, Kind.Number, Kind.Int32),
                "WriteBitsAt" => Signature(Kind.Void, Kind.BitArray, Kind.Int32, Kind.Int32),
                _ => false
            };
        if (binding is { Assembly: "Tsnet.Runtime", Namespace: "", Type: "TypedNumberStringArray" })
            return binding.Method switch
            {
                "Create" => Signature(Kind.NumberStringArray, Kind.Double),
                "Length" => Signature(Kind.Double, Kind.NumberStringArray),
                "ReadIteration" => Signature(Kind.PrimitiveValue, Kind.NumberStringArray, Kind.Double),
                "ReadValue" => Signature(Kind.PrimitiveValue, Kind.NumberStringArray, Kind.Number),
                "Slice" => Signature(Kind.NumberStringArray, Kind.NumberStringArray, Kind.Number, Kind.Number),
                "WriteNumber" => Signature(Kind.Void, Kind.NumberStringArray, Kind.Number, Kind.Number),
                "WriteString" => Signature(Kind.Void, Kind.NumberStringArray, Kind.Number, Kind.OptionalString),
                "PushNumber" => Signature(Kind.Double, Kind.NumberStringArray, Kind.Number),
                "PushString" => Signature(Kind.Double, Kind.NumberStringArray, Kind.OptionalString),
                "PushPrimitive" => Signature(Kind.Double, Kind.NumberStringArray, Kind.PrimitiveValue),
                "DiscardPop" => Signature(Kind.Void, Kind.NumberStringArray),
                "Update" => Signature(Kind.Double, Kind.NumberStringArray, Kind.Number, Kind.Boolean, Kind.Boolean),
                "TypeOf" => Signature(Kind.String, Kind.NumberStringArray, Kind.Number),
                _ => false
            };
        if (binding is { Assembly: "Tsnet.Runtime", Namespace: "", Type: "TypedStringArray" })
            return binding.Method switch
            {
                "Create" => Signature(Kind.StringArray, Kind.Number),
                "Missing" => Signature(Kind.StringArray),
                "IsMissing" => Signature(Kind.Boolean, Kind.StringArray),
                "Split" => Signature(Kind.StringArray, Kind.String, Kind.OptionalString, Kind.Number),
                "SpreadText" => Signature(Kind.StringArray, Kind.OptionalString),
                "Slice" => Signature(Kind.StringArray, Kind.StringArray, Kind.Number, Kind.Number),
                "At" => Signature(Kind.OptionalString, Kind.StringArray, Kind.Number),
                "Includes" => Signature(Kind.Boolean, Kind.StringArray, Kind.OptionalString, Kind.Number),
                "Shift" => Signature(Kind.OptionalString, Kind.StringArray),
                "SpliceTail" => Signature(Kind.StringArray, Kind.StringArray, Kind.Number, Kind.Boolean),
                "Length" => Signature(Kind.Double, Kind.StringArray),
                "SetLength" => Signature(Kind.Void, Kind.StringArray, Kind.Double),
                "Read" => Signature(Kind.OptionalString, Kind.StringArray, Kind.Number),
                "Write" => Signature(Kind.Void, Kind.StringArray, Kind.Number, Kind.OptionalString),
                "Push" => Signature(Kind.Double, Kind.StringArray, Kind.OptionalString),
                "TryAppendRange" or "TryAppendNonEmptyRange" =>
                    Signature(Kind.Boolean, Kind.StringArray, Kind.StringArray, Kind.Double, Kind.Double),
                "Pop" => Signature(Kind.OptionalString, Kind.StringArray),
                "Join" => Signature(Kind.String, Kind.StringArray, Kind.String),
                "RequireReceiver" => Signature(Kind.StringArray, Kind.StringArray, Kind.String),
                "RequireIndexReceiver" => Signature(Kind.StringArray, Kind.StringArray, Kind.Number),
                "RequireIterable" => Signature(Kind.StringArray, Kind.StringArray),
                "IterationLength" => Signature(Kind.Int32, Kind.StringArray),
                "ReadIterationElement" => Signature(Kind.OptionalString, Kind.StringArray, Kind.Int32),
                "WriteIterationElement" => Signature(Kind.Void, Kind.StringArray, Kind.Int32, Kind.String),
                _ => false
            };
        if (binding is { Assembly: "Tsnet.Runtime", Namespace: "", Type: "TypedNumberMap" })
            return binding.Method switch
            {
                "Create" or "CreateOrdered" => Signature(Kind.NumericMap),
                "SlotCount" => Signature(Kind.Int32, Kind.NumericMap),
                "DenseValues" => function.Output == new Storage(Kind.Array, Element: Kind.Double) &&
                    function.Inputs.SequenceEqual([new Storage(Kind.NumericMap)]),
                "FirstKey" => Signature(Kind.Double, Kind.NumericMap),
                "IsLive" => Signature(Kind.Boolean, Kind.NumericMap, Kind.Int32),
                "KeyAt" or "ValueAt" => Signature(Kind.Number, Kind.NumericMap, Kind.Int32),
                "Reserve" => Signature(Kind.Void, Kind.NumericMap, Kind.Double, Kind.Double),
                "Size" => Signature(Kind.Double, Kind.NumericMap),
                "Set" => Signature(Kind.NumericMap, Kind.NumericMap, Kind.Number, Kind.Number),
                "SetRaw" => Signature(Kind.NumericMap, Kind.NumericMap, Kind.Double, Kind.Double),
                "Get" => Signature(Kind.Number, Kind.NumericMap, Kind.Number),
                "GetRaw" => Signature(Kind.Number, Kind.NumericMap, Kind.Double),
                "Has" or "Delete" => Signature(Kind.Boolean, Kind.NumericMap, Kind.Number),
                "HasRaw" or "DeleteRaw" => Signature(Kind.Boolean, Kind.NumericMap, Kind.Double),
                "Clear" => Signature(Kind.Void, Kind.NumericMap),
                _ => false
            };
        if (binding is { Assembly: "Tsnet.Runtime", Namespace: "", Type: "TypedNumberSet" })
            return binding.Method switch
            {
                "Create" => Signature(Kind.NumericSet),
                "SlotCount" => Signature(Kind.Int32, Kind.NumericSet),
                "FirstKey" or "Size" => Signature(Kind.Double, Kind.NumericSet),
                "IsDense" => Signature(Kind.Boolean, Kind.NumericSet),
                "IsLive" => Signature(Kind.Boolean, Kind.NumericSet, Kind.Int32),
                "KeyAt" => Signature(Kind.Number, Kind.NumericSet, Kind.Int32),
                "Add" => Signature(Kind.NumericSet, Kind.NumericSet, Kind.Number),
                "AddRaw" => Signature(Kind.NumericSet, Kind.NumericSet, Kind.Double),
                "Has" or "Delete" => Signature(Kind.Boolean, Kind.NumericSet, Kind.Number),
                "HasRaw" or "DeleteRaw" => Signature(Kind.Boolean, Kind.NumericSet, Kind.Double),
                "Clear" => Signature(Kind.Void, Kind.NumericSet),
                _ => false
            };
        if (IsTypedPromiseBinding(binding))
            return binding.Method switch
            {
                "ResolveNumber" => Signature(Kind.ClrNumberPromise, Kind.Number),
                "CreateNumber" => Signature(Kind.ClrNumberPromise, Kind.ClrNumberExecutor),
                "ThenNumber" => Signature(Kind.ClrNumberPromise, Kind.ClrNumberPromise, Kind.ClrNumberUnaryDelegate),
                "AllNumbers" => Signature(Kind.ClrNumberArrayPromise, Kind.ClrNumberPromiseList),
                "ThenNumberArray" => Signature(Kind.ClrNumberPromise, Kind.ClrNumberArrayPromise, Kind.ClrNumberArrayDelegate),
                "ThenNumberDiscarded" => Signature(Kind.Void, Kind.ClrNumberPromise, Kind.ClrNumberResolver),
                "EnqueueMicrotask" => function.Output.Kind == Kind.Void && function.Inputs.SequenceEqual([
                    new Storage(Kind.ClrDelegate, Signature: new([], new Storage(Kind.Void)))
                ]),
                "EnqueueTimeout" => function.Output.Kind == Kind.Void && function.Inputs.SequenceEqual([
                    new Storage(Kind.ClrDelegate, Signature: new([], new Storage(Kind.Void))), new Storage(Kind.Double)
                ]),
                _ => false
            };
        if (binding is not { Assembly: "Tsnet.Runtime", Namespace: "", Type: "Js" }) return false;
        return binding.Method switch
        {
            // These helpers only box an already typed scalar. They do not
            // inspect or dispatch on the value, so typed code may call them
            // when an explicit any boundary needs CLR object storage.
            "MlirBoxNumber" => Signature(Kind.Value, Kind.Double),
            "BoxNumber" => Signature(Kind.Value, Kind.Number),
            "BoxBoolean" => Signature(Kind.Value, Kind.OptionalBoolean),
            "MlirBoxBoolean" => Signature(Kind.Value, Kind.Boolean),
            "MlirBoxNullableString" => Signature(Kind.Value, Kind.OptionalString),
            "MlirBoxString" => Signature(Kind.Value, Kind.String),
            "ToInt32" => Signature(Kind.Int32, Kind.Double),
            "Now" => Signature(Kind.Double),
            "MlirDateNow" => Signature(Kind.Double),
            "MlirLocalDateField" => Signature(Kind.Double, Kind.Double, Kind.Int32),
            "MlirClipDate" => Signature(Kind.Double, Kind.Double),
            "MlirParseDate" => Signature(Kind.Double, Kind.String),
            "MlirDateFromPrimitive" => Signature(Kind.Double, Kind.PrimitiveValue),
            "MlirDateFromNumericParts" => Signature(Kind.Double, Kind.Double, Kind.Double, Kind.Double,
                Kind.Double, Kind.Double, Kind.Double, Kind.Double),
            "MlirReadByteNumber" => Signature(Kind.Number, Kind.ByteReadBuffer, Kind.Double),
            "MlirTryTypedForwardByteCopy" => Signature(Kind.Boolean, Kind.ByteReadBuffer, Kind.Double, Kind.Boolean, Kind.Double, Kind.Double),
            "MlirTypedBytePrefix" => Signature(Kind.Int32, Kind.ByteReadBuffer, Kind.Double, Kind.Double, Kind.Double),
            "MlirByteViewPrefix" => Signature(Kind.Int32, Kind.ByteView, Kind.Double, Kind.Double, Kind.Double),
            "MlirReadByteAt" => Signature(Kind.Int32, Kind.ByteReadBuffer, Kind.Int32),
            "MlirReadTypedByteAtUnchecked" => Signature(Kind.Int32, Kind.ByteReadBuffer, Kind.Int32),
            "MlirTypedByteWindowPosition" => Signature(Kind.Int32, Kind.ByteReadBuffer, Kind.Double, Kind.Int32, Kind.Int32),
            "MlirReadByteOrZero" => Signature(Kind.Int32, Kind.ByteReadBuffer, Kind.Double),
            "MlirReadByteNumberAtLong" => Signature(Kind.Number, Kind.ByteReadBuffer, Kind.Int64),
            "MlirReadByteOrZeroAtLong" => Signature(Kind.Int32, Kind.ByteReadBuffer, Kind.Int64),
            "RequireFieldReceiver" or "RequirePropertyReceiver" => Signature(Kind.Void, Kind.Boolean, Kind.String),
            "RequireIterableValue" => Signature(Kind.Void, Kind.Boolean),
            "LoopLimit" => Signature(Kind.Int32, Kind.Double),
            "MlirRecordListAtIndex" => Signature(Kind.Int32, Kind.Number, Kind.Int32),
            "CanonicalNumber" => Signature(Kind.Double, Kind.Double),
            "MlirHasPackedNumberBuffer" => function.Output == new Storage(Kind.Boolean) &&
                function.Inputs.SequenceEqual([new Storage(Kind.Array, Element: Kind.Double)]),
            "Remainder" or "Power" => Signature(Kind.Double, Kind.Double, Kind.Double),
            "MlirRequireString" => Signature(Kind.String, Kind.String, Kind.Boolean),
            "MlirRequireNullableString" => Signature(Kind.String, Kind.OptionalString),
            "MlirRepeatText" => Signature(Kind.String, Kind.String, Kind.Number),
            "MlirTrimText" or "MlirTrimStartText" or "MlirTrimEndText" or
                "MlirUpperText" or "MlirLowerText" => Signature(Kind.String, Kind.String),
            "MlirTrimmedTextEquals" => Signature(Kind.Boolean, Kind.String, Kind.String),
            "MlirSliceText" or "MlirSubstringText" or "MlirSubstrText" =>
                Signature(Kind.String, Kind.String, Kind.Number, Kind.Number),
            "MlirStringIndexOf" or "MlirStringLastIndexOf" => Signature(Kind.Double, Kind.String, Kind.String, Kind.Number),
            "MlirStringIncludes" or "MlirStringStartsWith" or "MlirStringEndsWith" =>
                Signature(Kind.Boolean, Kind.String, Kind.String, Kind.Number),
            "MlirJsonStringifyString" => Signature(Kind.OptionalString, Kind.OptionalString),
            "MlirReadCharCode" => Signature(Kind.Double, Kind.String, Kind.Number),
            "MlirReadCharCodeAt" => Signature(Kind.Double, Kind.String, Kind.Double),
            "MlirReadCharCodeAtInt" => Signature(Kind.Double, Kind.String, Kind.Int32),
            "MlirReadCharCodeAtBounded" => Signature(Kind.Double, Kind.String, Kind.Double),
            "MlirReadCharCodeAtBoundedInt" => Signature(Kind.Double, Kind.String, Kind.Int32),
            "MlirReadCharCodeAtBoundedInt32" => Signature(Kind.Int32, Kind.String, Kind.Double),
            "MlirScanCodeUnit" => Signature(Kind.Double, Kind.String, Kind.Double, Kind.Double),
            "MlirScanAnyCodeUnit" => Signature(Kind.Double, Kind.String, Kind.Double, Kind.Double, Kind.Double, Kind.Double),
            "MlirReadChar" => Signature(Kind.String, Kind.String, Kind.Number),
            "MlirReadCodePoint" => Signature(Kind.Number, Kind.String, Kind.Number),
            "MlirReadStringIndex" => Signature(Kind.OptionalString, Kind.OptionalString, Kind.Number),
            "MlirReplaceText" => Signature(Kind.String, Kind.String, Kind.String, Kind.String),
            "MlirStringDispatchLength" => Signature(Kind.Int32, Kind.String),
            "MlirStringDispatchCharacter" => Signature(Kind.Int32, Kind.String, Kind.Int32),
            "CheckInitialized" => Signature(Kind.Void, Kind.Boolean),
            "MlirNumberText" => Signature(Kind.String, Kind.Double),
            "MlirParseNumber" => Signature(Kind.Double, Kind.OptionalString),
            "MlirConsoleNumberText" => Signature(Kind.String, Kind.Double),
            "MlirBooleanText" => Signature(Kind.String, Kind.Boolean),
            "MlirWriteNumber" => Signature(Kind.Void, Kind.Double),
            "MlirWriteBoolean" => Signature(Kind.Void, Kind.Boolean),
            "MlirWriteString" => Signature(Kind.Void, Kind.String),
            "MlirByteCodeUnits" => Signature(Kind.String, Kind.ByteReadBuffer),
            "MlirByteViewCodeUnits" => Signature(Kind.String, Kind.ByteView),
            "MlirCodeUnit" => Signature(Kind.String, Kind.Double),
            "MlirCodeUnitPair" => Signature(Kind.String, Kind.Double, Kind.Double),
            "MlirWriteOptionalNumber" => Signature(Kind.Void, Kind.Number),
            "MlirWriteOptionalBoolean" => Signature(Kind.Void, Kind.OptionalBoolean),
            "MlirNewUint32Array" => Signature(Kind.Uint32Array, Kind.Int32),
            "MlirNewUint32ArrayNumber" => Signature(Kind.Uint32Array, Kind.Double),
            "MlirUint32ArrayLength" => Signature(Kind.Double, Kind.Uint32Array),
            "MlirReadUint32Array" => Signature(Kind.Number, Kind.Uint32Array, Kind.Double),
            "MlirReadUint32ArrayAt" => Signature(Kind.Number, Kind.Uint32Array, Kind.Int32),
            "MlirReadUint32Bits" => Signature(Kind.Int32, Kind.Uint32Array, Kind.Double),
            "MlirReadUint32BitsAt" => Signature(Kind.Int32, Kind.Uint32Array, Kind.Int32),
            "MlirWriteUint32Array" => Signature(Kind.Void, Kind.Uint32Array, Kind.Double, Kind.Double),
            "MlirWriteUint32ArrayAt" => Signature(Kind.Void, Kind.Uint32Array, Kind.Int32, Kind.Double),
            "MlirWriteUint32Bits" => Signature(Kind.Void, Kind.Uint32Array, Kind.Double, Kind.Int32),
            "MlirWriteUint32BitsAt" => Signature(Kind.Void, Kind.Uint32Array, Kind.Int32, Kind.Int32),
            "MlirNewUint16Array" => Signature(Kind.Uint16Array, Kind.Double),
            "MlirUint16ArrayLength" => Signature(Kind.Double, Kind.Uint16Array),
            "MlirReadUint16Array" => Signature(Kind.Number, Kind.Uint16Array, Kind.Double),
            "MlirReadUint16Bits" => Signature(Kind.Int32, Kind.Uint16Array, Kind.Double),
            "MlirReadUint16BitsAt" => Signature(Kind.Int32, Kind.Uint16Array, Kind.Int32),
            "MlirWriteUint16BitsAt" => Signature(Kind.Void, Kind.Uint16Array, Kind.Int32, Kind.Int32),
            "MlirWriteUint16Array" => Signature(Kind.Void, Kind.Uint16Array, Kind.Double, Kind.Double),
            "MlirUpdateUint16Array" => Signature(Kind.Void, Kind.Uint16Array, Kind.Double, Kind.Int32),
            "MlirNewInt32Array" => Signature(Kind.Int32Array, Kind.Double),
            "MlirInt32ArrayLength" => Signature(Kind.Double, Kind.Int32Array),
            "MlirReadInt32Array" => Signature(Kind.Number, Kind.Int32Array, Kind.Double),
            "MlirReadInt32Bits" => Signature(Kind.Int32, Kind.Int32Array, Kind.Double),
            "MlirReadInt32BitsAt" => Signature(Kind.Int32, Kind.Int32Array, Kind.Int32),
            "MlirWriteInt32BitsAt" => Signature(Kind.Void, Kind.Int32Array, Kind.Int32, Kind.Int32),
            "MlirWriteInt32Array" => Signature(Kind.Void, Kind.Int32Array, Kind.Double, Kind.Double),
            "MlirUint8ArrayLength" => Signature(Kind.Double, Kind.ByteReadBuffer),
            "MlirCheckedUint8ArrayLength" => Signature(Kind.Double, Kind.ByteReadBuffer),
            "MlirCheckedUint16ArrayLength" => Signature(Kind.Double, Kind.Uint16Array),
            "MlirCheckedInt32ArrayLength" => Signature(Kind.Double, Kind.Int32Array),
            "MlirCheckByteJoinReceiver" => Signature(Kind.Void, Kind.ByteReadBuffer),
            "MlirJoinByteArray" => Signature(Kind.String, Kind.ByteReadBuffer, Kind.String),
            "MlirJoinByteView" => Signature(Kind.String, Kind.ByteView, Kind.String),
            "MlirNewUint8Array" => Signature(Kind.ByteReadBuffer, Kind.Double),
            "MlirEncodeUtf8" => Signature(Kind.ByteReadBuffer, Kind.String),
            "MlirMissingUint8Array" => Signature(Kind.ByteReadBuffer),
            "MlirMissingUint16Array" => Signature(Kind.Uint16Array),
            "MlirMissingInt32Array" => Signature(Kind.Int32Array),
            "MlirNullUint8Array" => Signature(Kind.ByteReadBuffer),
            "MlirNullUint16Array" => Signature(Kind.Uint16Array),
            "MlirNullInt32Array" => Signature(Kind.Int32Array),
            "MlirUint8ArrayPresent" => Signature(Kind.Boolean, Kind.ByteReadBuffer),
            "MlirUint16ArrayPresent" => Signature(Kind.Boolean, Kind.Uint16Array),
            "MlirInt32ArrayPresent" => Signature(Kind.Boolean, Kind.Int32Array),
            "MlirRequireUint8ArrayIndex" => Signature(Kind.ByteReadBuffer, Kind.ByteReadBuffer, Kind.Number),
            "MlirRequireUint16ArrayIndex" => Signature(Kind.Uint16Array, Kind.Uint16Array, Kind.Number),
            "MlirRequireInt32ArrayIndex" => Signature(Kind.Int32Array, Kind.Int32Array, Kind.Number),
            "MlirWriteUint8Array" => Signature(Kind.Void, Kind.ByteReadBuffer, Kind.Double, Kind.Double),
            "MlirCopyByteWindow" => Signature(Kind.ByteReadBuffer, Kind.ByteReadBuffer, Kind.Number, Kind.Number),
            "MlirSetByteWindow" => Signature(Kind.Void, Kind.ByteReadBuffer, Kind.ByteReadBuffer, Kind.Number, Kind.Number, Kind.Number),
            "MlirCloneByteArray" => Signature(Kind.ByteReadBuffer, Kind.ByteReadBuffer),
            "MlirWholeByteView" or "MlirOptionalByteView" => Signature(Kind.ByteView, Kind.ByteReadBuffer),
            "MlirByteViewPresent" => Signature(Kind.Boolean, Kind.ByteView),
            "MlirSubarrayByteView" => Signature(Kind.ByteView, Kind.ByteView, Kind.Number, Kind.Number),
            "MlirByteViewLength" => Signature(Kind.Double, Kind.ByteView),
            "MlirCheckedByteViewLength" => Signature(Kind.Double, Kind.ByteView),
            "MlirRequireByteViewIndex" => Signature(Kind.ByteView, Kind.ByteView, Kind.Number),
            "MlirReadByteView" => Signature(Kind.Number, Kind.ByteView, Kind.Double),
            "MlirReadByteViewBits" => Signature(Kind.Int32, Kind.ByteView, Kind.Double),
            "MlirReadByteViewBitsAt" => Signature(Kind.Int32, Kind.ByteView, Kind.Int32),
            "MlirWriteByteView" => Signature(Kind.Void, Kind.ByteView, Kind.Double, Kind.Double),
            "MlirCopyByteView" => Signature(Kind.ByteReadBuffer, Kind.ByteView, Kind.Number, Kind.Number),
            "MlirSetByteView" => Signature(Kind.Void, Kind.ByteView, Kind.ByteView, Kind.Number, Kind.Number, Kind.Number),
            "MlirWholeUint16View" or "MlirOptionalUint16View" => Signature(Kind.Uint16View, Kind.Uint16Array),
            "MlirUint16ViewPresent" => Signature(Kind.Boolean, Kind.Uint16View),
            "MlirSubarrayUint16View" => Signature(Kind.Uint16View, Kind.Uint16View, Kind.Number, Kind.Number),
            "MlirUint16ViewLength" => Signature(Kind.Double, Kind.Uint16View),
            "MlirReadUint16View" => Signature(Kind.Number, Kind.Uint16View, Kind.Double),
            "MlirWriteUint16View" => Signature(Kind.Void, Kind.Uint16View, Kind.Double, Kind.Double),
            "MlirUint16ViewToBytes" => Signature(Kind.ByteReadBuffer, Kind.Uint16View),
            "MlirUint16ArrayToBytes" => Signature(Kind.ByteReadBuffer, Kind.Uint16Array),
            "MlirInt32ArrayToBytes" => Signature(Kind.ByteReadBuffer, Kind.Int32Array),
            _ => false
        };

        bool Signature(Kind result, params Kind[] inputs) =>
            function.Output == new Storage(result) && function.Inputs.SequenceEqual(inputs.Select(kind => new Storage(kind)));
    }

    static bool IsTypedPromiseBinding(MlirExternalBinding binding) =>
        binding is { Assembly: "Tsnet.Runtime", Namespace: "", Type: "TypedPromiseRuntime" };

    static MlirTypedRejectionException Disabled(string function, MlirSourceLocation? source, string reason)
    {
        string location = source == null ? "" : $" at {Text(source.FileHex)}:{source.Line}:{source.Column}";
        return new($"Dynamic code is disabled. Cannot emit {reason} in '{function}'{location}.") { FunctionName = function };
    }
}
