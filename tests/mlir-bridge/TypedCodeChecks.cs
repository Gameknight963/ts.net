using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.Loader;
using Tsnet.Mlir;

static class TypedCodeChecks
{
    internal static void Check()
    {
        using var session = new MlirSession();
        const string raw = "builtin.module()";
        const string typed = """
            module {
              func.func private @unused(!tsnet.value) -> !tsnet.value
              func.func @twice(%x: f64) -> f64 {
                %result = arith.addf %x, %x : f64
                return %result : f64
              }
              func.func @optional(%x: !tsnet.optional_string) { return }
            }
            """;
        using var assembly = new PEReader(new MemoryStream(session.CompileAssembly(typed, "TypedOnly", pipeline: raw, noDynamic: true)));
        if (!assembly.HasMetadata) throw new InvalidOperationException("Typed arithmetic did not emit an assembly");

        Reject("module { func.func @erased(%x: !tsnet.value) { return } }");
        Reject("module { func.func @array(%x: memref<1x!tsnet.value>) { return } }");
        Reject("module { func.func @erased_delegate(%x: !tsnet.clr_delegate<(!tsnet.value) -> f64>) { return } }");
        Reject("module { func.func @erased_delegate(%x: !tsnet.clr_delegate<() -> !tsnet.value>) { return } }");
        Reject("""module { func.func @undeclared(%x: !tsnet.clr_class<"Missing">) { return } }""");
        const string external = """
            module {
              func.func private @external(f64) -> f64
              func.func @call(%x: f64) -> f64 {
                %value = func.call @external(%x) : (f64) -> f64
                return %value : f64
              }
            }
            """;
        Reject(external, new("Tsnet.Runtime", "", "Js", "GetNumber"));
        Reject(external, new("Tsnet.Runtime", "", "Js", "ToInt32"));
        Reject("module { func.func @main() { return } }", runtimeEntry: true);
        CheckDelegates(session);
        CheckRecursiveRecords(session);
        CheckLinkedClasses(session);
        CheckClassListBases(session);
        CheckFreshRecordFields(session);
        CheckFreshRecordArguments(session);
        CheckRecordListFieldPresence(session);
        CheckRecordListResults(session);
        CheckTypedInlining(session);
        CheckSharedLoopInlining(session);
        CheckRecursiveInlining(session, 130);
        CheckRecursiveInlining(session, 1, branching: true);
        CheckProjectedByteStores(session);
        CheckStringScanBindings(session);
        CheckOptionalStringGuard(session);
        Console.WriteLine("PASS typed emission and rejection of dynamic storage, runtime calls, and entry points");

        void Reject(string source, MlirExternalBinding? externalBinding = null, bool runtimeEntry = false)
        {
            try
            {
                session.CompileAssembly(source, "Rejected",
                    externalBinding == null ? null : new Dictionary<string, MlirExternalBinding> { ["external"] = externalBinding },
                    pipeline: raw, entryFunction: runtimeEntry ? "main" : null, useRuntimeEntry: runtimeEntry, noDynamic: true);
            }
            catch (MlirTypedRejectionException)
            {
                return;
            }
            throw new InvalidOperationException("A dynamic assembly passed typed-only validation");
        }
    }

    static void CheckRecordListResults(MlirSession session)
    {
        const string list = "!tsnet.clr_record_list<{count = !tsnet.number}>";
        const string result = "!tsnet.record_list_result<{count = !tsnet.number}>";
        const string raw = "builtin.module()";
        string source = $$"""
            module {
              func.func @pack(%list: {{list}}, %present: i1, %flag: i1) -> {{result}} {
                %missing = "tsnet.clr_record_missing"() : () -> {{list}}
                %rows = arith.select %present, %list, %missing : {{list}}
                %value = "tsnet.record_list_result_pack"(%rows, %flag) : ({{list}}, i1) -> {{result}}
                return %value : {{result}}
              }
              func.func @observe(%present: i1, %flag: i1, %overwrite: i1) -> f64 {
                %index = arith.constant 0 : index
                %slot = "tsnet.local"() : () -> memref<1x{{result}}>
                %list = "tsnet.clr_list_new"() : () -> {{list}}
                %value = func.call @pack(%list, %present, %flag) : ({{list}}, i1, i1) -> {{result}}
                memref.store %value, %slot[%index] : memref<1x{{result}}>
                cf.cond_br %overwrite, ^clear, ^read
              ^clear:
                %false = arith.constant false
                %missing = func.call @pack(%list, %false, %false) : ({{list}}, i1, i1) -> {{result}}
                memref.store %missing, %slot[%index] : memref<1x{{result}}>
                cf.br ^read
              ^read:
                %result = memref.load %slot[%index] : memref<1x{{result}}>
                %rows = "tsnet.record_list_result_list"(%result) : ({{result}}) -> {{list}}
                %complete = "tsnet.record_list_result_flag"(%result) : ({{result}}) -> i1
                %same = "tsnet.clr_record_equal"(%rows, %list) : ({{list}}, {{list}}) -> i1
                %null = "tsnet.clr_record_missing"() : () -> {{list}}
                %absent = "tsnet.clr_record_equal"(%rows, %null) : ({{list}}, {{list}}) -> i1
                %is_true = arith.andi %absent, %complete : i1
                %zero = arith.constant 0.0 : f64
                %one = arith.constant 1.0 : f64
                %two = arith.constant 2.0 : f64
                %done_tag = arith.select %is_true, %two, %zero : f64
                %tag = arith.select %same, %one, %done_tag : f64
                return %tag : f64
              }
            }
            """;
        foreach (string pipeline in new[] { raw, MlirSession.TypedDefaultPipeline })
        {
            byte[] image = session.CompileAssembly(source, "RecordListResults", pipeline: pipeline, noDynamic: true);
            var context = new AssemblyLoadContext("record list result", isCollectible: true);
            try
            {
                var program = context.LoadFromStream(new MemoryStream(image)).GetType("Program", throwOnError: true)!;
                var observe = program.GetMethod("observe")!.CreateDelegate<Func<bool, bool, bool, double>>();
                if (observe(false, false, false) != 0 || observe(false, true, false) != 2 ||
                    observe(true, false, false) != 1 || observe(true, true, false) != 1 || observe(true, true, true) != 0)
                    throw new InvalidOperationException("A mixed record list result changed its tag or list identity");
            }
            finally { context.Unload(); }
        }

        string wrongLayout = $$"""
            module {
              func.func @wrong(%list: {{list}}, %flag: i1) {
                %value = "tsnet.record_list_result_pack"(%list, %flag) : ({{list}}, i1) -> !tsnet.record_list_result<{other = !tsnet.number}>
                return
              }
            }
            """;
        try { session.Optimize(wrongLayout, raw); }
        catch (MlirException error) when (error.Message.Contains("matching CLR record list", StringComparison.Ordinal)) { return; }
        throw new InvalidOperationException("The native verifier accepted the wrong list layout");
    }

    static void CheckStringScanBindings(MlirSession session)
    {
        const string source = """
            module {
              func.func private @__tsnet_require_string(!tsnet.string, i1) -> !tsnet.string
              func.func private @__tsnet_read_char_code(!tsnet.string, !tsnet.number) -> f64
              func.func private @__tsnet_scan_code_unit(!tsnet.string, f64, f64) -> f64
              func.func private @__tsnet_scan_any_code_unit(!tsnet.string, f64, f64, f64, f64) -> f64
              func.func @scan(%text: !tsnet.string, %start: f64) -> f64 {
                %length = "tsnet.string_length"(%text) : (!tsnet.string) -> f64
                %true = arith.constant true
                %needle = arith.constant 97.0 : f64
                %one = arith.constant 1.0 : f64
                cf.br ^test(%start : f64)
              ^test(%index: f64):
                %valid = arith.cmpf olt, %index, %length : f64
                cf.cond_br %valid, ^check, ^done
              ^check:
                %position = "tsnet.number_pack"(%index, %true) : (f64, i1) -> !tsnet.number
                %code = func.call @__tsnet_read_char_code(%text, %position) : (!tsnet.string, !tsnet.number) -> f64
                %match = arith.cmpf oeq, %code, %needle : f64
                cf.cond_br %match, ^done, ^advance
              ^advance:
                %next = arith.addf %index, %one : f64
                cf.br ^test(%next : f64)
              ^done:
                return %index : f64
              }
            }
            """;
        var bindings = new Dictionary<string, MlirExternalBinding>
        {
            ["__tsnet_require_string"] = new("Tsnet.Runtime", "", "Js", "MlirRequireString"),
            ["__tsnet_read_char_code"] = new("Tsnet.Runtime", "", "Js", "MlirReadCharCode"),
            ["__tsnet_scan_code_unit"] = new("Tsnet.Runtime", "", "Js", "MlirScanCodeUnit"),
        };
        var standard = References(source);
        if (!standard.Contains("MlirScanCodeUnit") || standard.Contains("MlirReadCharCode"))
            throw new InvalidOperationException("An effect-free scan should call the span search helper");
        // Providing the one-character helper does not authorize the multi-character helper.
        if (!References(TwoNeedles(write: false)).Contains("MlirReadCharCode"))
            throw new InvalidOperationException("The delimiter loop must keep its scalar path without its helper binding");
        bindings["__tsnet_scan_any_code_unit"] = new("Tsnet.Runtime", "", "Js", "MlirScanAnyCodeUnit");
        var multiple = References(TwoNeedles(write: false));
        if (!multiple.Contains("MlirScanAnyCodeUnit") || multiple.Contains("MlirReadCharCode"))
            throw new InvalidOperationException("A scan may reuse a prior load of its second delimiter");
        var written = References(TwoNeedles(write: true));
        if (written.Contains("MlirScanAnyCodeUnit") || !written.Contains("MlirReadCharCode"))
            throw new InvalidOperationException("A write between the read and the loop prevents reusing the read");

        string scalar = source
            .Replace("func.func private @__tsnet_read_char_code(!tsnet.string, !tsnet.number) -> f64",
                """
                func.func private @__tsnet_read_char_code(!tsnet.string, !tsnet.number) -> f64
                func.func private @__tsnet_read_char_code_at(!tsnet.string, f64) -> f64
                """)
            .Replace("@__tsnet_read_char_code(%text, %position) : (!tsnet.string, !tsnet.number)",
                "@__tsnet_read_char_code_at(%text, %index) : (!tsnet.string, f64)");
        bindings["__tsnet_read_char_code_at"] = new("Tsnet.Runtime", "", "Js", "MlirReadCharCodeAt");
        var scalarScan = References(scalar);
        if (!scalarScan.Contains("MlirScanCodeUnit") || scalarScan.Contains("MlirReadCharCodeAt"))
            throw new InvalidOperationException("An effect-free scan should also accept a scalar index");
        bindings["__tsnet_read_char_code_at"] = new("CustomAssembly", "", "Custom", "CustomScalarCharacterRead");
        var remappedScalar = References(scalar);
        if (!remappedScalar.Contains("CustomScalarCharacterRead") || remappedScalar.Contains("MlirScanCodeUnit"))
            throw new InvalidOperationException("A trusted nullable reader does not authorize a custom scalar reader");
        bindings.Remove("__tsnet_read_char_code_at");

        bindings["__tsnet_read_char_code"] = new("CustomAssembly", "", "Custom", "CustomCharacterRead");
        var remapped = References(source);
        if (!remapped.Contains("CustomCharacterRead") || remapped.Contains("MlirScanCodeUnit"))
            throw new InvalidOperationException("The scan must preserve a caller-provided character reader");

        HashSet<string> References(string input)
        {
            using var pe = new PEReader(new MemoryStream(session.CompileAssembly(input, "ScanBindings", bindings)));
            var metadata = pe.GetMetadataReader();
            return metadata.MemberReferences.Select(handle => metadata.GetString(metadata.GetMemberReference(handle).Name)).ToHashSet();
        }

        static string TwoNeedles(bool write) => source
            .Replace("cf.br ^test(%start : f64)", $$"""
                %prior = "tsnet.static_read"() {slot = "second"} : () -> f64
                {{(write ? "\"tsnet.static_write\"(%needle) {slot = \"second\"} : (f64) -> ()" : "")}}
                cf.br ^test(%start : f64)
                """)
            .Replace("cf.cond_br %match, ^done, ^advance", """
                cf.cond_br %match, ^joined(%true : i1), ^second
                ^second:
                %other = "tsnet.static_read"() {slot = "second"} : () -> f64
                %otherMatch = arith.cmpf oeq, %code, %other : f64
                cf.br ^joined(%otherMatch : i1)
                ^joined(%either: i1):
                cf.cond_br %either, ^done, ^advance
                """);
    }

    static void CheckOptionalStringGuard(MlirSession session)
    {
        const string source = """
            module {
              func.func private @__tsnet_require_string(!tsnet.string, i1) -> !tsnet.string
              func.func private @__tsnet_require_nullable_string(!tsnet.optional_string) -> !tsnet.string
              func.func @require(%input: !tsnet.optional_string, %other: !tsnet.optional_string) -> !tsnet.string {
                %payload = "tsnet.string_payload"(%input) : (!tsnet.optional_string) -> !tsnet.string
                %defined = "tsnet.string_defined"(%input) : (!tsnet.optional_string) -> i1
                %result = func.call @__tsnet_require_string(%payload, %defined) : (!tsnet.string, i1) -> !tsnet.string
                return %result : !tsnet.string
              }
            }
            """;
        const string original = "MlirRequireString", fused = "MlirRequireNullableString";
        var bindings = new Dictionary<string, MlirExternalBinding>
        {
            ["__tsnet_require_string"] = new("Tsnet.Runtime", "", "Js", original),
            ["__tsnet_require_nullable_string"] = new("Tsnet.Runtime", "", "Js", fused),
        };
        byte[] Compile(string input, string pipeline = MlirSession.TypedDefaultPipeline, bool typed = true) =>
            session.CompileAssembly(input, "OptionalStringGuard", bindings, pipeline: pipeline, noDynamic: typed);
        static HashSet<string> References(byte[] image)
        {
            using var pe = new PEReader(new MemoryStream(image));
            var metadata = pe.GetMetadataReader();
            return metadata.MemberReferences.Select(handle => metadata.GetString(metadata.GetMemberReference(handle).Name)).ToHashSet();
        }
        var image = Compile(source);
        var optimized = References(image);
        if (!optimized.Contains(fused) || optimized.Overlaps([original, "MlirNullableStringPayload", "MlirNullableStringDefined"]))
            throw new InvalidOperationException("A required optional string should use one runtime call");
        var raw = References(Compile(source, "builtin.module()"));
        if (!raw.Contains(original) || raw.Contains(fused))
            throw new InvalidOperationException("The raw pipeline must preserve the two-argument guard");
        string mixed = source.Replace("string_defined\"(%input)", "string_defined\"(%other)");
        var mixedImage = Compile(mixed);
        var mixedRefs = References(mixedImage);
        if (!mixedRefs.Contains(original) || mixedRefs.Contains(fused))
            throw new InvalidOperationException("Projections from different strings must retain the original guard");

        var context = new AssemblyLoadContext("OptionalStringGuard", isCollectible: true);
        try
        {
            var require = context.LoadFromStream(new MemoryStream(image)).GetType("Program", true)!
                .GetMethod("require")!.CreateDelegate<Func<string?, string?, string>>();
            if (require("text", null) != "text" || require("", null) != "")
                throw new InvalidOperationException("The fused guard changed a defined string");
            try
            {
                require(null, "text");
                throw new Exception("The fused guard accepted a missing string");
            }
            catch (InvalidOperationException error) when (error.Message == "Cannot read property of undefined") { }
        }
        finally { context.Unload(); }

        bindings["__tsnet_require_string"] = new("CustomAssembly", "", "Custom", "CustomRequireString");
        var remapped = References(Compile(source, MlirSession.DefaultPipeline, typed: false));
        if (!remapped.Contains("CustomRequireString") || remapped.Contains(fused))
            throw new InvalidOperationException("The guard must preserve a caller-provided runtime binding");
    }

    static void CheckProjectedByteStores(MlirSession session)
    {
        const string source = """
            module {
              func.func private @write(!tsnet.uint8_array, f64, f64)
              func.func @store(%array: !tsnet.uint8_array, %index: i32, %value: i32) {
                %key = arith.uitofp %index : i32 to f64
                %item = arith.uitofp %value : i32 to f64
                func.call @write(%array, %key, %item) : (!tsnet.uint8_array, f64, f64) -> ()
                return
              }
            }
            """;
        var bindings = new Dictionary<string, MlirExternalBinding>
        {
            ["write"] = new("Tsnet.Runtime", "", "Js", "MlirWriteUint8Array")
        };
        var image = session.CompileAssembly(source, "ProjectedByteStores", bindings, pipeline: "builtin.module()", noDynamic: true);
        var context = new AssemblyLoadContext("ProjectedByteStores", isCollectible: true);
        try
        {
            var program = context.LoadFromStream(new MemoryStream(image)).GetType("Program", true)!;
            var store = program.GetMethod("store")!.CreateDelegate<Action<byte[], int, int>>();
            byte[] array = [0];
            store(array, 0, -2);
            store(array, -1, 0);
            if (array[0] != 254) throw new InvalidOperationException("Projected unsigned byte store wrote the wrong value");
            store(null!, -1, 0);
            try { store(null!, 0, 0); }
            catch (NullReferenceException) { return; }
            throw new InvalidOperationException("A valid index into a null byte array did not throw");
        }
        finally { context.Unload(); }
    }

    static void CheckRecursiveInlining(MlirSession session, int additions, bool branching = false)
    {
        string chain = string.Join('\n', Enumerable.Range(0, additions).Select(i =>
            $"%sum{i} = arith.addf {(i == 0 ? "%x" : $"%sum{i - 1}")}, %one : f64"));
        string Method(string name, string other, bool repeat = false)
        {
            string tail = repeat ? $"""
                %second_input = arith.addf %sum{additions - 1}, %one : f64
                %second = func.call @{other}(%next, %second_input) : (f64, f64) -> f64
                %total = arith.addf %result, %second : f64
                return %total : f64
                """ : "return %result : f64";
            return $$"""
                func.func private @{{name}}(%depth: f64, %x: f64) -> f64 {
                  %zero = arith.constant 0.0 : f64
                  %one = arith.constant 1.0 : f64
                  %done = arith.cmpf oeq, %depth, %zero : f64
                  cf.cond_br %done, ^base, ^step
                ^base:
                  return %x : f64
                ^step:
                  %next = arith.subf %depth, %one : f64
                  {{chain}}
                  %result = func.call @{{other}}(%next, %sum{{additions - 1}}) : (f64, f64) -> f64
                  {{tail}}
                }
                """;
        }
        string source = $$"""
            module {
              {{Method("even", "odd", branching)}}
              {{Method("odd", "even")}}
              func.func private @increment(%x: f64) -> f64 {
                %one = arith.constant 1.0 : f64
                %result = arith.addf %x, %one : f64
                return %result : f64
              }
              func.func @ordinary(%x: f64) -> f64 {
                %result = func.call @increment(%x) : (f64) -> f64
                return %result : f64
              }
              func.func @run(%depth: f64, %x: f64) -> f64 {
                %result = func.call @even(%depth, %x) : (f64, f64) -> f64
                return %result : f64
              }
            }
            """;
        var context = new AssemblyLoadContext("RecursiveInlining", isCollectible: true);
        try {
            foreach (var (name, pipeline) in new[] {
                ("Typed", MlirSession.TypedDefaultPipeline),
                ("Full", "builtin.module(tsnet-inline-typed{full-inlining=true})")
            }) {
                string optimized = session.Optimize(source, pipeline);
                if (!optimized.Contains("call @odd", StringComparison.Ordinal) ||
                    !optimized.Contains("call @even", StringComparison.Ordinal))
                    throw new InvalidOperationException("Mutually recursive calls that can grow quickly must stay separate");
                if (optimized.Contains("call @increment", StringComparison.Ordinal))
                    throw new InvalidOperationException("An unrelated acyclic call should still inline");
                byte[] bytes = session.CompileAssembly(source, name + "RecursiveInlining", pipeline: pipeline, noDynamic: true);
                var program = context.LoadFromStream(new MemoryStream(bytes)).GetType("Program", true)!;
                var run = program.GetMethod("run")!.CreateDelegate<Func<double, double, double>>();
                if (run(0, 2) != 2 || run(3, 2) != (branching ? 24 : 3 * additions + 2))
                    throw new InvalidOperationException("Keeping mutually recursive calls changed the result");
            }
        }
        finally { context.Unload(); }
    }

    static void CheckSharedLoopInlining(MlirSession session)
    {
        static string Source(int additions, bool twoCalls, bool proof)
        {
            var arithmetic = new System.Text.StringBuilder();
            string last = "%x";
            for (int i = 0; i < additions; i++)
            {
                string next = $"%sum{i}";
                arithmetic.AppendLine($"    {next} = arith.addf {last}, %one : f64");
                last = next;
            }
            string result = proof ? """
                %present = arith.constant true
                %donePacked = "tsnet.number_pack"(%acc, %present) : (f64, i1) -> !tsnet.number
                %defined = "tsnet.number_defined"(%donePacked) : (!tsnet.number) -> i1
                %checked = "tsnet.proven_number"(%acc, %defined) : (f64, i1) -> f64
                return %checked : f64
                """ : "return %acc : f64";
            string second = twoCalls ? """
                %y = arith.constant 5.0 : f64
                %packedY = "tsnet.number_pack"(%y, %true) : (f64, i1) -> !tsnet.number
                %right = func.call @shared(%count, %packedY) : (i32, !tsnet.number) -> f64
                %result = arith.addf %left, %right : f64
                return %result : f64
                """ : "return %left : f64";
            return $$"""
                module {
                  func.func private @helper(%x: f64) -> !tsnet.number {
                    %one = arith.constant 1.0 : f64
                    %present = arith.constant true
                {{arithmetic}}    %result = "tsnet.number_pack"({{last}}, %present) : (f64, i1) -> !tsnet.number
                    return %result : !tsnet.number
                  }
                  func.func private @shared(%count: i32, %input: !tsnet.number) -> f64 {
                    %zero = arith.constant 0 : i32
                    %one = arith.constant 1 : i32
                    %empty = arith.constant 0.0 : f64
                    %inputValue = "tsnet.number_payload"(%input) : (!tsnet.number) -> f64
                    %seedPresent = "tsnet.number_defined"(%input) : (!tsnet.number) -> i1
                    %seed = arith.select %seedPresent, %inputValue, %empty : f64
                    cf.br ^check(%zero, %seed : i32, f64)
                  ^check(%index: i32, %acc: f64):
                    %more = arith.cmpi slt, %index, %count : i32
                    cf.cond_br %more, ^body, ^done
                  ^body:
                    %packed = func.call @helper(%acc) : (f64) -> !tsnet.number
                    %value = "tsnet.number_payload"(%packed) : (!tsnet.number) -> f64
                    %next = arith.addi %index, %one : i32
                    cf.br ^check(%next, %value : i32, f64)
                  ^done:
                {{result}}
                  }
                  func.func @run() -> f64 {
                    %count = arith.constant 2 : i32
                    %x = arith.constant 3.0 : f64
                    %true = arith.constant true
                    %packedX = "tsnet.number_pack"(%x, %true) : (f64, i1) -> !tsnet.number
                    %left = func.call @shared(%count, %packedX) : (i32, !tsnet.number) -> f64
                {{second}}
                  }
                }
                """;
        }

        string large = Source(390, twoCalls: true, proof: false);
        string optimized = session.Optimize(large, MlirSession.TypedDefaultPipeline);
        if (!optimized.Contains("call @shared", StringComparison.Ordinal) ||
            optimized.Contains("call @helper", StringComparison.Ordinal))
            throw new InvalidOperationException("A shared loop with a large expanded body lost its function boundary");
        foreach (string inlineCase in new[] { Source(2, true, false), Source(390, false, false), Source(390, true, true) })
            if (session.Optimize(inlineCase, MlirSession.TypedDefaultPipeline).Contains("call @shared", StringComparison.Ordinal))
                throw new InvalidOperationException("A small, single-use, or proof-dependent loop stopped inlining");

        byte[] image = session.CompileAssembly(large, "SharedLoopInlining",
            pipeline: MlirSession.TypedDefaultPipeline, noDynamic: true);
        var context = new AssemblyLoadContext("SharedLoopInlining", isCollectible: true);
        try
        {
            double value = context.LoadFromStream(new MemoryStream(image)).GetType("Program", true)!
                .GetMethod("run")!.CreateDelegate<Func<double>>()();
            if (value != 8 + 4 * 390)
                throw new InvalidOperationException("Retaining the shared loop changed its result");
        }
        finally { context.Unload(); }
    }

    static void CheckTypedInlining(MlirSession session)
    {
        const int additions = 1000;
        var chain = new System.Text.StringBuilder();
        string previous = "%x";
        for (int index = 0; index < additions; ++index)
        {
            string next = $"%sum{index}";
            chain.AppendLine($"    {next} = arith.addf {previous}, %one : f64");
            previous = next;
        }
        string source = $$"""
            module {
              func.func private @helper(%x: f64) -> !tsnet.number {
                %one = arith.constant 1.0 : f64
                %present = arith.constant true
            {{chain}}
                %result = "tsnet.number_pack"({{previous}}, %present) : (f64, i1) -> !tsnet.number
                return %result : !tsnet.number
              }
              func.func private @wrapper(%x: f64) -> !tsnet.number {
                %result = func.call @helper(%x) : (f64) -> !tsnet.number
                return %result : !tsnet.number
              }
              func.func @run(%x: f64) -> f64 {
                %first = func.call @wrapper(%x) : (f64) -> !tsnet.number
                %second = func.call @helper(%x) : (f64) -> !tsnet.number
                %left = "tsnet.number_payload"(%first) : (!tsnet.number) -> f64
                %right = "tsnet.number_payload"(%second) : (!tsnet.number) -> f64
                %result = arith.addf %left, %right : f64
                return %result : f64
              }
            }
            """;
        string optimized = session.Optimize(source, MlirSession.TypedDefaultPipeline);
        if (!optimized.Contains("func.func private @helper", StringComparison.Ordinal) ||
            !optimized.Contains("call @helper", StringComparison.Ordinal) ||
            optimized.Contains("@wrapper", StringComparison.Ordinal) ||
            optimized.Contains("tsnet.keep_call", StringComparison.Ordinal))
            throw new InvalidOperationException("The large shared method was inlined or its caller could not be inlined");

        string sharedWrapper = source
            .Replace("func.func private @wrapper", "func.func @wrapper", StringComparison.Ordinal)
            .Replace("%second = func.call @helper", "%second = func.call @wrapper", StringComparison.Ordinal);
        string wrapperOutput = session.Optimize(sharedWrapper, MlirSession.TypedDefaultPipeline);
        if (!wrapperOutput.Contains("call @wrapper", StringComparison.Ordinal) ||
            wrapperOutput.Contains("@helper", StringComparison.Ordinal))
            throw new InvalidOperationException("A shared wrapper should absorb its single-use helper and remain callable");

        string needsProof = source.Replace("%result = arith.addf %left, %right : f64", """
            %present = "tsnet.number_defined"(%first) : (!tsnet.number) -> i1
            %checked = "tsnet.proven_number"(%left, %present) : (f64, i1) -> f64
            %result = arith.addf %checked, %right : f64
            """, StringComparison.Ordinal);
        string initial = session.Optimize(needsProof, MlirSession.TypedDefaultPipeline);
        if (!initial.Contains("tsnet.proven_number", StringComparison.Ordinal))
            throw new InvalidOperationException("The typed inlining retry fixture did not require a proof");

        const int kernelAdditions = 600;
        string kernelChain = string.Join('\n', chain.ToString().Split('\n').Take(kernelAdditions));
        const int helperCalls = 5;
        string input = "%x";
        var caller = new System.Text.StringBuilder();
        for (int i = 0; i < helperCalls; i++)
        {
            string result = $"%part{i}";
            caller.AppendLine($"    {result}_packed = func.call @repeated({input}) : (f64) -> !tsnet.number");
            caller.AppendLine($"    {result} = \"tsnet.number_payload\"({result}_packed) : (!tsnet.number) -> f64");
            input = result;
        }
        string expansion = $$"""
            module {
              func.func private @kernel(%x: f64) -> f64 {
                %one = arith.constant 1.0 : f64
            {{kernelChain}}
                return %sum{{kernelAdditions - 1}} : f64
              }
              func.func private @repeated(%x: f64) -> !tsnet.number {
                %first = func.call @kernel(%x) : (f64) -> f64
                %second = func.call @kernel(%first) : (f64) -> f64
                %present = arith.constant true
                %result = "tsnet.number_pack"(%second, %present) : (f64, i1) -> !tsnet.number
                return %result : !tsnet.number
              }
              func.func @run(%x: f64) -> f64 {
            {{caller}}
                return {{input}} : f64
              }
            }
            """;
        var context = new AssemblyLoadContext("TypedInlining", isCollectible: true);
        try
        {
            foreach (bool needsRetry in new[] { false, true })
            {
                byte[] image = session.CompileAssembly(needsRetry ? needsProof : source, $"Inlining{needsRetry}",
                    pipeline: MlirSession.TypedDefaultPipeline, noDynamic: true);
                var program = context.LoadFromStream(new MemoryStream(image)).GetType("Program", true)!;
                var run = program.GetMethod("run")!.CreateDelegate<Func<double, double>>();
                var helper = program.GetMethod("helper", System.Reflection.BindingFlags.NonPublic |
                    System.Reflection.BindingFlags.Static);
                if (run(5) != 2 * (5 + additions) || (helper == null) != needsRetry)
                    throw new InvalidOperationException("The typed inlining decision changed the result or failed to retry");
            }

            string oneRetry = $$"""
                module {
                  func.func private @needs_caller(%key: !tsnet.number) -> f64 {
                    %one = arith.constant 1.0 : f64
                    %x = "tsnet.number_payload"(%key) : (!tsnet.number) -> f64
                    %known = "tsnet.number_defined"(%key) : (!tsnet.number) -> i1
                {{chain}}
                    %proof = "tsnet.proven_number"(%x, %known) : (f64, i1) -> f64
                    %result = arith.addf {{previous}}, %proof : f64
                    return %result : f64
                  }
                  func.func private @independent(%x: f64) -> !tsnet.number {
                    %one = arith.constant 1.0 : f64
                    %present = arith.constant true
                {{chain}}
                    %result = "tsnet.number_pack"({{previous}}, %present) : (f64, i1) -> !tsnet.number
                    return %result : !tsnet.number
                  }
                  func.func @run(%x: f64) -> f64 {
                    %present = arith.constant true
                    %key = "tsnet.number_pack"(%x, %present) : (f64, i1) -> !tsnet.number
                    %first = func.call @needs_caller(%key) : (!tsnet.number) -> f64
                    %second = func.call @independent(%x) : (f64) -> !tsnet.number
                    %right = "tsnet.number_payload"(%second) : (!tsnet.number) -> f64
                    %result = arith.addf %first, %right : f64
                    return %result : f64
                  }
                }
                """;
            string separate = session.Optimize(oneRetry, MlirSession.TypedDefaultPipeline);
            if (!separate.Contains("call @needs_caller", StringComparison.Ordinal) ||
                !separate.Contains("call @independent", StringComparison.Ordinal) ||
                !separate.Contains("tsnet.proven_number", StringComparison.Ordinal))
                throw new InvalidOperationException("The first attempt must retain both functions and the unresolved proof");

            byte[] retried = session.CompileAssembly(oneRetry, "SelectiveInlineRetry",
                pipeline: MlirSession.TypedDefaultPipeline, noDynamic: true);
            var selective = context.LoadFromStream(new MemoryStream(retried)).GetType("Program", true)!;
            const System.Reflection.BindingFlags privateStatic = System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Static;
            if (selective.GetMethod("run")!.CreateDelegate<Func<double, double>>()(5) != 3 * 5 + 2 * additions ||
                selective.GetMethod("needs_caller", privateStatic) != null ||
                selective.GetMethod("independent", privateStatic) == null)
                throw new InvalidOperationException("Retry inlined a function whose proof was valid independently");

            string oneLargeBranch = oneRetry.Replace(
                "func.call @independent(%x) : (f64) -> !tsnet.number",
                "\"tsnet.number_pack\"(%x, %present) : (f64, i1) -> !tsnet.number", StringComparison.Ordinal);
            string inlined = session.Optimize(oneLargeBranch, MlirSession.TypedDefaultPipeline);
            if (inlined.Contains("call @needs_caller", StringComparison.Ordinal) ||
                inlined.Contains("tsnet.proven_number", StringComparison.Ordinal))
                throw new InvalidOperationException("An isolated large body should inline when its proof depends on the caller");

            string budgetedIr = session.Optimize(expansion, "builtin.module(tsnet-inline-typed{inlining-threshold=100})");
            if (!budgetedIr.Contains("tsnet.kept_large_calls", StringComparison.Ordinal) ||
                !budgetedIr.Contains(Convert.ToHexString("repeated"u8), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Repeated wrappers must stay separate when their combined expansion is large");
            byte[] bounded = session.CompileAssembly(expansion, "BoundedExpansion",
                pipeline: MlirSession.TypedDefaultPipeline, noDynamic: true);
            var budgeted = context.LoadFromStream(new MemoryStream(bounded)).GetType("Program", true)!;
            double budgetedResult = budgeted.GetMethod("run")!.CreateDelegate<Func<double, double>>()(3);
            if (budgetedResult != 3 + helperCalls * 2 * kernelAdditions ||
                !budgetedIr.Contains("call @repeated", StringComparison.Ordinal))
                throw new InvalidOperationException($"The repeated wrapper changed the result or was inlined: {budgetedResult}");
            foreach (int callerAdditions in new[] { 2, 270 })
            {
                string callerChain = string.Join('\n', chain.ToString().Split('\n').Take(callerAdditions));
                string wrapped = $$"""
                    module {
                      func.func private @kernel(%argument: !tsnet.number) -> f64 {
                        %one = arith.constant 1.0 : f64
                        %x = "tsnet.number_payload"(%argument) : (!tsnet.number) -> f64
                        %present = "tsnet.number_defined"(%argument) : (!tsnet.number) -> i1
                    {{chain}}
                        %checked = "tsnet.proven_number"({{previous}}, %present) : (f64, i1) -> f64
                        return %checked : f64
                      }
                      func.func @wrapper(%x: f64) -> !tsnet.number {
                        %present = arith.constant true
                        %argument = "tsnet.number_pack"(%x, %present) : (f64, i1) -> !tsnet.number
                        %result = func.call @kernel(%argument) : (!tsnet.number) -> f64
                        %packed = "tsnet.number_pack"(%result, %present) : (f64, i1) -> !tsnet.number
                        return %packed : !tsnet.number
                      }
                      func.func @run(%x: f64) -> f64 {
                        %one = arith.constant 1.0 : f64
                    {{callerChain}}
                        %packed = func.call @wrapper(%sum{{callerAdditions - 1}}) : (f64) -> !tsnet.number
                        %result = "tsnet.number_payload"(%packed) : (!tsnet.number) -> f64
                        return %result : f64
                      }
                    }
                    """;
                string output = session.Optimize(wrapped, MlirSession.TypedDefaultPipeline);
                bool keepsWrapper = output.Contains("call @wrapper", StringComparison.Ordinal);
                bool keepsKernel = output.Contains("call @kernel", StringComparison.Ordinal);
                bool unresolvedProof = output.Contains("tsnet.proven_number", StringComparison.Ordinal);
                if (keepsWrapper != (callerAdditions == 270) || keepsKernel || unresolvedProof)
                    throw new InvalidOperationException($"Unexpected inlining for caller with {callerAdditions} additions. " +
                        $"Wrapper call: {keepsWrapper}, kernel call: {keepsKernel}, unresolved proof: {unresolvedProof}.");

                byte[] image = session.CompileAssembly(wrapped, $"TypedWrapper{callerAdditions}",
                    pipeline: MlirSession.TypedDefaultPipeline, noDynamic: true);
                var program = context.LoadFromStream(new MemoryStream(image)).GetType("Program", true)!;
                if (program.GetMethod("run")!.CreateDelegate<Func<double, double>>()(5) != 5 + additions + callerAdditions)
                    throw new InvalidOperationException("Retaining the wrapper changed the result");
            }

            const int helperAdditions = 600;
            string helperChain = string.Join('\n', chain.ToString().Split('\n').Take(helperAdditions));
            string repeated = $$"""
                module {
                  func.func private @helper(%x: f64) -> !tsnet.number {
                    %one = arith.constant 1.0 : f64
                    %present = arith.constant true
                {{helperChain}}
                    %result = "tsnet.number_pack"(%sum599, %present) : (f64, i1) -> !tsnet.number
                    return %result : !tsnet.number
                  }
                  func.func private @shared(%x: f64) -> !tsnet.number {
                    %first = func.call @helper(%x) : (f64) -> !tsnet.number
                    %left = "tsnet.number_payload"(%first) : (!tsnet.number) -> f64
                    %second = func.call @helper(%left) : (f64) -> !tsnet.number
                    %right = "tsnet.number_payload"(%second) : (!tsnet.number) -> f64
                    %one = arith.constant 1.0 : f64
                    %present = arith.constant true
                {{chain}}
                    %total = arith.addf {{previous}}, %right : f64
                    %result = "tsnet.number_pack"(%total, %present) : (f64, i1) -> !tsnet.number
                    return %result : !tsnet.number
                  }
                  func.func @run(%x: f64) -> f64 {
                    %first = func.call @shared(%x) : (f64) -> !tsnet.number
                    %left = "tsnet.number_payload"(%first) : (!tsnet.number) -> f64
                    %second = func.call @shared(%left) : (f64) -> !tsnet.number
                    %right = "tsnet.number_payload"(%second) : (!tsnet.number) -> f64
                    return %right : f64
                  }
                }
                """;
            string withOtherCaller = repeated.Replace("func.func @run", """
                func.func @other(%x: f64) -> !tsnet.number {
                  %value = func.call @helper(%x) : (f64) -> !tsnet.number
                  return %value : !tsnet.number
                }
                func.func @run
                """, StringComparison.Ordinal);
            foreach (string fixture in new[] { repeated, withOtherCaller })
            {
                string output = session.Optimize(fixture, MlirSession.TypedDefaultPipeline);
                if (!output.Contains("call @shared", StringComparison.Ordinal) ||
                    output.Contains("call @helper", StringComparison.Ordinal) != (fixture == repeated))
                    throw new InvalidOperationException("Keep repeated calls separate only when they all belong to one retained method");
            }

            byte[] repeatedImage = session.CompileAssembly(repeated, "RepeatedTypedHelper",
                pipeline: MlirSession.TypedDefaultPipeline, noDynamic: true);
            var repeatedProgram = context.LoadFromStream(new MemoryStream(repeatedImage)).GetType("Program", true)!;
            var repeatedRun = repeatedProgram.GetMethod("run")!.CreateDelegate<Func<double, double>>();
            if (repeatedRun(5) != 4 * 5 + 3 * (additions + 2 * helperAdditions))
                throw new InvalidOperationException("Keeping the repeated helper separate changed the result");
        }
        finally { context.Unload(); }
    }

    static void CheckRecordListFieldPresence(MlirSession session)
    {
        const string record = "!tsnet.clr_record<{offset = !tsnet.number}>";
        const string list = "!tsnet.clr_record_list<{offset = !tsnet.number}>";
        const string write = $$"""
            "tsnet.clr_record_write"(ROW, %number) {field = "offset"} : ({{record}}, !tsnet.number) -> ()
            """;
        string source = $$"""
            func.func @run(%index: i32, %value: f64, %write: i1) -> i1 {
              %list = "tsnet.clr_list_new"() : () -> {{list}}
              %first = "tsnet.clr_record_new"() : () -> {{record}}
              %second = "tsnet.clr_record_new"() : () -> {{record}}
              %true = arith.constant true
              %number = "tsnet.number_pack"(%value, %true) : (f64, i1) -> !tsnet.number
              {{write.Replace("ROW", "%first", StringComparison.Ordinal)}}
              cf.cond_br %write, ^write, ^skip
            ^write:
              CONDITIONAL_WRITE
              cf.br ^join
            ^skip:
              cf.br ^join
            ^join:
              ALWAYS_WRITE
              "tsnet.clr_list_append"(%list, %first) : ({{list}}, {{record}}) -> ()
              "tsnet.clr_list_append"(%list, %second) : ({{list}}, {{record}}) -> ()
              %row = "tsnet.clr_list_read"(%list, %index) {null_on_missing = true} : ({{list}}, i32) -> {{record}}
              ROW_WRITE
              %field = "tsnet.clr_record_read"(%row) {field = "offset"} : ({{record}}) -> !tsnet.number
              %defined = "tsnet.number_defined"(%field) : (!tsnet.number) -> i1
              return %defined : i1
            }
            """;
        string Write(string row) => write.Replace("ROW", row, StringComparison.Ordinal);
        var cases = new[]
        {
            (Always: Write("%second"), Conditional: "", Mutation: "", Fold: true),
            (Always: "", Conditional: Write("%second"), Mutation: "", Fold: false),
            (Always: "", Conditional: "", Mutation: "", Fold: false),
            (Always: Write("%second"), Conditional: "", Mutation: Write("%row"), Fold: false),
        };
        foreach (var (always, conditional, mutation, fold) in cases)
        {
            string fixture = source.Replace("ALWAYS_WRITE", always, StringComparison.Ordinal)
                .Replace("CONDITIONAL_WRITE", conditional, StringComparison.Ordinal)
                .Replace("ROW_WRITE", mutation, StringComparison.Ordinal);
            string result = session.Optimize(fixture, "builtin.module(tsnet-scalar-records,canonicalize)");
            if (result.Contains("\"tsnet.number_defined\"", StringComparison.Ordinal) == fold ||
                !result.Contains("\"tsnet.clr_record_read\"", StringComparison.Ordinal))
                throw new InvalidOperationException("A list field presence check was folded without preserving its read or proving every row");
        }
    }

    static void CheckFreshRecordArguments(MlirSession session)
    {
        const string record = "!tsnet.clr_record<{offset = !tsnet.number}>";
        const string pipeline = "builtin.module(tsnet-scalar-records,canonicalize{top-down=false})";
        const string read = "%value = \"tsnet.clr_record_read\"(%state) {field = \"offset\"} : (" + record + ") -> !tsnet.number";
        string Write(string receiver, string value) => $$"""
            %seed = arith.constant {{value}} : f64
            %yes = arith.constant true
            %written = "tsnet.number_pack"(%seed, %yes) : (f64, i1) -> !tsnet.number
            "tsnet.clr_record_write"({{receiver}}, %written) {field = "offset"} : ({{record}}, !tsnet.number) -> ()
            """;
        string runOnce = $$"""
            func.func @run(%supply: i1) -> !tsnet.number {
              %fresh = "tsnet.clr_record_new"() : () -> {{record}}
              cf.cond_br %supply, ^supply, ^ready(%fresh : {{record}})
            ^supply:
              CALLER_WRITE
              cf.br ^ready(%fresh : {{record}})
            ^ready(%argument: {{record}}):
              %result = func.call @peek(%argument) : ({{record}}) -> !tsnet.number
              return %result : !tsnet.number
            }
            """;
        string runTwice = $$"""
            func.func @run(%unused: i1) -> !tsnet.number {
              %fresh = "tsnet.clr_record_new"() : () -> {{record}}
              %yes = arith.constant true
              %no = arith.constant false
              cf.br ^again(%yes : i1)
            ^again(%first: i1):
              %result = func.call @peek(%fresh) : ({{record}}) -> !tsnet.number
              cf.cond_br %first, ^again(%no : i1), ^done
            ^done:
              return %result : !tsnet.number
            }
            """;
        string mixedCallers = runOnce.Replace("CALLER_WRITE", "") + $$"""

            func.func @other(%unknown: f64) -> !tsnet.number {
              %fresh = "tsnet.clr_record_new"() : () -> {{record}}
              %yes = arith.constant true
              %written = "tsnet.number_pack"(%unknown, %yes) : (f64, i1) -> !tsnet.number
              "tsnet.clr_record_write"(%fresh, %written) {field = "offset"} : ({{record}}, !tsnet.number) -> ()
              %result = func.call @peek(%fresh) : ({{record}}) -> !tsnet.number
              return %result : !tsnet.number
            }
            """;
        string loopedRead = $$"""
            %firstPass = arith.constant true
            %lastPass = arith.constant false
            cf.br ^read(%firstPass : i1)
            ^read(%first: i1):
              {{read}}
              {{Write("%state", "9.0")}}
              cf.cond_br %first, ^read(%lastPass : i1), ^return
            ^return:
            """;

        Check("Absent", runOnce.Replace("CALLER_WRITE", ""), read + "\n" + Write("%state", "9.0"),
            keepsRead: false, projectsIndex: false, null, null);
        Check("PresentZero", Supply("0.0"), read, keepsRead: true, projectsIndex: true, null, 0);
        Check("LargestIndex", Supply("2147483647.0"), read, keepsRead: true, projectsIndex: true, null, int.MaxValue);
        Check("NegativeZero", Supply("-0.0"), read, keepsRead: true, projectsIndex: false, null, -0.0);
        Check("Fraction", Supply("0.5"), read, keepsRead: true, projectsIndex: false, null, 0.5);
        Check("Overflow", Supply("2147483648.0"), read, keepsRead: true, projectsIndex: false, null, 2147483648.0);
        Check("PriorWrite", runOnce.Replace("CALLER_WRITE", ""), Write("%state", "9.0") + "\n" + read,
            keepsRead: true, projectsIndex: false, 9, 9);
        Check("RepeatedCall", runTwice, read + "\n" + Write("%state", "9.0"),
            keepsRead: true, projectsIndex: false, 9, 9);
        Check("MixedCallers", mixedCallers, read, keepsRead: true, projectsIndex: false, null, null);
        Check("LoopedRead", runOnce.Replace("CALLER_WRITE", ""), loopedRead,
            keepsRead: true, projectsIndex: false, 9, 9);
        string aliasedCall = runOnce.Replace("CALLER_WRITE", "").Replace(
            $"@peek(%argument) : ({record})", $"@peek(%argument, %argument) : ({record}, {record})");
        Check("AliasedArgument", aliasedCall, Write("%alias", "9.0") + "\n" + read,
            keepsRead: true, projectsIndex: false, 9, 9, $", %alias: {record}");

        string Supply(string value) => runOnce.Replace("CALLER_WRITE", Write("%fresh", value));

        void Check(string name, string caller, string body, bool keepsRead, bool projectsIndex,
            double? withoutSupply, double? withSupply, string extraParameter = "")
        {
            string source = $$"""
                module {
                  func.func private @peek(%state: {{record}}{{extraParameter}}) -> !tsnet.number {
                    {{body}}
                    return %value : !tsnet.number
                  }
                  {{caller}}
                }
                """;
            string optimized = session.Optimize(source, pipeline);
            if (optimized.Contains("tsnet.clr_record_read", StringComparison.Ordinal) != keepsRead ||
                optimized.Contains("arith.uitofp", StringComparison.Ordinal) != projectsIndex)
                throw new InvalidOperationException($"Unexpected fresh-record proof for {name}");

            var context = new AssemblyLoadContext(name, isCollectible: true);
            try
            {
                byte[] image = session.CompileAssembly(source, name, pipeline: pipeline, noDynamic: true);
                var program = context.LoadFromStream(new MemoryStream(image)).GetType("Program", true)!;
                var run = program.GetMethod("run")!.CreateDelegate<Func<bool, double?>>();
                if (Bits(run(false)) != Bits(withoutSupply) || Bits(run(true)) != Bits(withSupply))
                    throw new InvalidOperationException($"Fresh-record proof changed the value or presence for {name}");
            }
            finally { context.Unload(); }
        }

        static long? Bits(double? value) => value is double number ? BitConverter.DoubleToInt64Bits(number) : null;
    }

    static void CheckFreshRecordFields(MlirSession session)
    {
        const string record = "!tsnet.clr_record<{fallback = !tsnet.number, value = f64}>";
        const string source = $$"""
            module {
              func.func @run(%pick: i1) -> f64 {
                %fresh = "tsnet.clr_record_new"() : () -> {{record}}
                %value = arith.constant 7.0 : f64
                "tsnet.clr_record_write"(%fresh, %value) {field = "value"} : ({{record}}, f64) -> ()
                cf.cond_br %pick, ^left, ^right
              ^left:
                cf.br ^join(%fresh : {{record}})
              ^right:
                cf.br ^join(%fresh : {{record}})
              ^join(%alias: {{record}}):
                %stored = "tsnet.clr_record_read"(%alias) {field = "value"} : ({{record}}) -> f64
                %optional = "tsnet.clr_record_read"(%alias) {field = "fallback"} : ({{record}}) -> !tsnet.number
                %defined = "tsnet.number_defined"(%optional) : (!tsnet.number) -> i1
                %missing1 = "tsnet.clr_record_missing"() : () -> {{record}}
                %missing2 = "tsnet.clr_record_missing"() : () -> {{record}}
                %same = "tsnet.clr_record_equal"(%missing1, %missing2) : ({{record}}, {{record}}) -> i1
                %different = "tsnet.clr_record_equal"(%alias, %missing1) : ({{record}}, {{record}}) -> i1
                %unexpected = arith.ori %defined, %different : i1
                %zero = arith.constant 0.0 : f64
                %possible = arith.select %same, %stored, %zero : f64
                %answer = arith.select %unexpected, %zero, %possible : f64
                return %answer : f64
              }
              func.func @conditional(%pick: i1) -> f64 {
                %fresh = "tsnet.clr_record_new"() : () -> {{record}}
                cf.cond_br %pick, ^left, ^join(%fresh : {{record}})
              ^left:
                %value = arith.constant 9.0 : f64
                "tsnet.clr_record_write"(%fresh, %value) {field = "value"} : ({{record}}, f64) -> ()
                cf.br ^join(%fresh : {{record}})
              ^join(%alias: {{record}}):
                %result = "tsnet.clr_record_read"(%alias) {field = "value"} : ({{record}}) -> f64
                return %result : f64
              }
              func.func @optional(%pick: i1, %replace: i1) -> !tsnet.number {
                %fresh = "tsnet.clr_record_new"() : () -> {{record}}
                %yes = arith.constant true
                cf.cond_br %pick, ^first, ^join
              ^first:
                %zero = arith.constant 0.0 : f64
                %initial = "tsnet.number_pack"(%zero, %yes) : (f64, i1) -> !tsnet.number
                "tsnet.clr_record_write"(%fresh, %initial) {field = "fallback"} : ({{record}}, !tsnet.number) -> ()
                cf.cond_br %replace, ^second, ^join
              ^second:
                %nine = arith.constant 9.0 : f64
                %final = "tsnet.number_pack"(%nine, %yes) : (f64, i1) -> !tsnet.number
                "tsnet.clr_record_write"(%fresh, %final) {field = "fallback"} : ({{record}}, !tsnet.number) -> ()
                cf.br ^join
              ^join:
                %result = "tsnet.clr_record_read"(%fresh) {field = "fallback"} : ({{record}}) -> !tsnet.number
                return %result : !tsnet.number
              }
              func.func @same(%a: {{record}}, %b: {{record}}) -> i1 {
                %equal = "tsnet.clr_record_equal"(%a, %b) : ({{record}}, {{record}}) -> i1
                return %equal : i1
              }
              func.func @mixed(%pick: i1) -> f64 {
                %first = "tsnet.clr_record_new"() : () -> {{record}}
                %second = "tsnet.clr_record_new"() : () -> {{record}}
                %value = arith.constant 11.0 : f64
                "tsnet.clr_record_write"(%second, %value) {field = "value"} : ({{record}}, f64) -> ()
                cf.cond_br %pick, ^join(%first : {{record}}), ^join(%second : {{record}})
              ^join(%alias: {{record}}):
                %result = "tsnet.clr_record_read"(%alias) {field = "value"} : ({{record}}) -> f64
                return %result : f64
              }
              func.func @earlier() -> f64 {
                %fresh = "tsnet.clr_record_new"() : () -> {{record}}
                %result = "tsnet.clr_record_read"(%fresh) {field = "value"} : ({{record}}) -> f64
                %value = arith.constant 9.0 : f64
                "tsnet.clr_record_write"(%fresh, %value) {field = "value"} : ({{record}}, f64) -> ()
                return %result : f64
              }
              func.func @loop() -> f64 {
                %fresh = "tsnet.clr_record_new"() : () -> {{record}}
                %first = arith.constant true
                %finished = arith.constant false
                %value = arith.constant 9.0 : f64
                cf.br ^body(%first : i1)
              ^body(%again: i1):
                %result = "tsnet.clr_record_read"(%fresh) {field = "value"} : ({{record}}) -> f64
                "tsnet.clr_record_write"(%fresh, %value) {field = "value"} : ({{record}}, f64) -> ()
                cf.cond_br %again, ^body(%finished : i1), ^exit(%result : f64)
              ^exit(%answer: f64):
                return %answer : f64
              }
              func.func @reset() -> f64 {
                %first = arith.constant true
                %finished = arith.constant false
                %value = arith.constant 9.0 : f64
                cf.br ^body(%first : i1)
              ^body(%again: i1):
                %fresh = "tsnet.clr_record_new"() : () -> {{record}}
                %result = "tsnet.clr_record_read"(%fresh) {field = "value"} : ({{record}}) -> f64
                "tsnet.clr_record_write"(%fresh, %value) {field = "value"} : ({{record}}, f64) -> ()
                cf.cond_br %again, ^body(%finished : i1), ^exit(%result : f64)
              ^exit(%answer: f64):
                return %answer : f64
              }
            }
            """;
        const string pipeline = "builtin.module(tsnet-scalar-records,canonicalize)";
        string optimized = session.Optimize(source, pipeline);
        int boundary = optimized.IndexOf("func.func @mixed", StringComparison.Ordinal);
        int earlier = optimized.IndexOf("func.func @earlier", StringComparison.Ordinal);
        if (boundary < 0 || earlier < boundary ||
            optimized[..boundary].Contains("tsnet.clr_record_read", StringComparison.Ordinal) ||
            !optimized[boundary..earlier].Contains("tsnet.clr_record_read", StringComparison.Ordinal) ||
            !optimized.Contains("tsnet.clr_record_equal", StringComparison.Ordinal) ||
            optimized[earlier..].Contains("tsnet.clr_record_read", StringComparison.Ordinal) ||
            optimized.Contains("tsnet.local", StringComparison.Ordinal))
            throw new InvalidOperationException("Fresh record forwarding missed a proven field or rewrote an unknown reference");
        var context = new AssemblyLoadContext("FreshRecordFields", isCollectible: true);
        try
        {
            var bytes = session.CompileAssembly(source, "FreshRecordFields", pipeline: pipeline, noDynamic: true);
            var program = context.LoadFromStream(new MemoryStream(bytes)).GetType("Program", true)!;
            var run = program.GetMethod("run")!.CreateDelegate<Func<bool, double>>();
            var conditional = program.GetMethod("conditional")!.CreateDelegate<Func<bool, double>>();
            var optional = program.GetMethod("optional")!.CreateDelegate<Func<bool, bool, double?>>();
            var mixed = program.GetMethod("mixed")!.CreateDelegate<Func<bool, double>>();
            var firstRead = program.GetMethod("earlier")!.CreateDelegate<Func<double>>();
            var loopRead = program.GetMethod("loop")!.CreateDelegate<Func<double>>();
            var reset = program.GetMethod("reset")!.CreateDelegate<Func<double>>();
            if (run(false) != 7 || run(true) != 7 || conditional(false) != 0 || conditional(true) != 9 ||
                optional(false, true) != null || optional(true, false) != 0 || optional(true, true) != 9 ||
                mixed(false) != 11 || mixed(true) != 0 || firstRead() != 0 || loopRead() != 9 || reset() != 0)
                throw new InvalidOperationException("Fresh record forwarding changed the branch result");
        }
        finally { context.Unload(); }
    }

    static void CheckRecursiveRecords(MlirSession session)
    {
        const string fields = "{next = \"self\", value = f64}";
        const string record = "!tsnet.clr_record<" + fields + ">";
        const string list = "!tsnet.clr_record_list<" + fields + ">";
        const string wrapper = "!tsnet.clr_record<{child = " + record + ", link = \"self\"}>";
        const string source = $$"""
            module {
              func.func @run() -> i1 {
                %head = "tsnet.clr_record_new"() : () -> {{record}}
                %tail = "tsnet.clr_record_new"() : () -> {{record}}
                %parent = "tsnet.clr_record_new"() : () -> {{wrapper}}
                %unset = "tsnet.clr_record_read"(%head) {field = "next"} : ({{record}}) -> {{record}}
                %missing = "tsnet.clr_record_missing"() : () -> {{record}}
                %isMissing = "tsnet.clr_record_equal"(%unset, %missing) : ({{record}}, {{record}}) -> i1
                "tsnet.clr_record_write"(%head, %tail) {field = "next"} : ({{record}}, {{record}}) -> ()
                "tsnet.clr_record_write"(%tail, %head) {field = "next"} : ({{record}}, {{record}}) -> ()
                "tsnet.clr_record_write"(%parent, %parent) {field = "link"} : ({{wrapper}}, {{wrapper}}) -> ()
                "tsnet.clr_record_write"(%parent, %head) {field = "child"} : ({{wrapper}}, {{record}}) -> ()
                %linked = "tsnet.clr_record_read"(%parent) {field = "link"} : ({{wrapper}}) -> {{wrapper}}
                %nested = "tsnet.clr_record_read"(%linked) {field = "child"} : ({{wrapper}}) -> {{record}}
                %rows = "tsnet.clr_list_new"() : () -> {{list}}
                "tsnet.clr_list_append"(%rows, %nested) : ({{list}}, {{record}}) -> ()
                %zero = arith.constant 0 : i32
                %start = "tsnet.clr_list_read"(%rows, %zero) : ({{list}}, i32) -> {{record}}
                %end = "tsnet.clr_record_read"(%start) {field = "next"} : ({{record}}) -> {{record}}
                %again = "tsnet.clr_record_read"(%end) {field = "next"} : ({{record}}) -> {{record}}
                %cycle = "tsnet.clr_record_equal"(%again, %head) : ({{record}}, {{record}}) -> i1
                %ok = arith.andi %cycle, %isMissing : i1
                return %ok : i1
              }
            }
            """;
        foreach (string pipeline in new[] { "builtin.module()", MlirSession.DefaultPipeline })
        {
            var context = new AssemblyLoadContext("TypedRecursiveRecords", isCollectible: true);
            try
            {
                var bytes = session.CompileAssembly(source, "TypedRecursiveRecords", pipeline: pipeline, noDynamic: true);
                var assembly = context.LoadFromStream(new MemoryStream(bytes));
                var run = assembly.GetType("Program", true)!.GetMethod("run")!.CreateDelegate<Func<bool>>();
                if (!run()) throw new InvalidOperationException("Recursive field reads lost null or record identity");

                var types = assembly.GetTypes();
                var node = types.Single(t => t.GetField("next") != null);
                var outer = types.Single(t => t.GetField("link") != null);
                if (node.GetField("next")!.FieldType != node || outer.GetField("link")!.FieldType != outer ||
                    outer.GetField("child")!.FieldType != node)
                    throw new InvalidOperationException("A recursive field did not use the declaring CLR type");
            }
            finally { context.Unload(); }
        }

        string invalid = source.Replace($"(%head, %tail) {{field = \"next\"}} : ({record}, {record})",
            $"(%head, %parent) {{field = \"next\"}} : ({record}, {wrapper})", StringComparison.Ordinal);
        try { session.CompileAssembly(invalid, "WrongRecursiveRecord", pipeline: "builtin.module()", noDynamic: true); }
        catch (MlirException error) when (error.Diagnostics.Contains("value type must match a field", StringComparison.Ordinal))
        {
            return;
        }
        throw new InvalidOperationException("The verifier accepted a recursive field write of another layout");
    }

    static void CheckClassListBases(MlirSession session)
    {
        CheckClassListBase(session, namedToken: true);
        CheckClassListBase(session, namedToken: false);
    }

    static void CheckClassListBase(MlirSession session, bool namedToken)
    {
        const string tokens = """!tsnet.clr_class<"Tokens">""";
        const string fields = $"{{owner = {tokens}}}";
        const string record = $"!tsnet.clr_record<{fields}>";
        string token = namedToken ? """!tsnet.clr_class<"Token">""" : record;
        string list = namedToken ? $"!tsnet.clr_list<{token}>" : $"!tsnet.clr_record_list<{fields}>";
        string tokenDefinition = namedToken ? $"Token = {record}," : "";
        const string link = "!tsnet.clr_record<{href = !tsnet.string}>";
        const string links = "!tsnet.clr_record_map<{href = !tsnet.string}>";
        string copy = namedToken ? "" : $$"""
              func.func @copy(%items: {{list}}) -> {{list}} {
                %copy = "tsnet.clr_list_copy"(%items) : ({{list}}) -> {{list}}
                return %copy : {{list}}
              }
            """;
        string source = $$"""
            module attributes {tsnet.class_layouts = {
              {{tokenDefinition}}
              Tokens = !tsnet.clr_record<{links = {{links}}}>
            }, tsnet.class_list_bases = {Tokens = {{list}}} } {
              func.func @asList(%tokens: {{tokens}}) -> {{list}} {
                %list = "tsnet.clr_list_upcast"(%tokens) : ({{tokens}}) -> {{list}}
                return %list : {{list}}
              }
              func.func @append(%items: {{list}}, %item: {{token}}) {
                "tsnet.clr_list_append"(%items, %item) : ({{list}}, {{token}}) -> ()
                return
              }
              func.func @create() -> {{tokens}} {
                %tokens = "tsnet.clr_record_new"() : () -> {{tokens}}
                %links = "tsnet.clr_record_map_new"() : () -> {{links}}
                %link = "tsnet.clr_record_new"() : () -> {{link}}
                %name = "tsnet.string_constant"() {value = "__proto__"} : () -> !tsnet.string
                %href = "tsnet.string_constant"() {value = "/plain"} : () -> !tsnet.string
                "tsnet.clr_record_write"(%link, %href) {field = "href"} : ({{link}}, !tsnet.string) -> ()
                "tsnet.clr_record_map_write"(%links, %name, %link) : ({{links}}, !tsnet.string, {{link}}) -> ()
                "tsnet.clr_record_write"(%tokens, %links) {field = "links"} : ({{tokens}}, {{links}}) -> ()
                %list = func.call @asList(%tokens) : ({{tokens}}) -> {{list}}
                %token = "tsnet.clr_record_new"() : () -> {{token}}
                "tsnet.clr_record_write"(%token, %tokens) {field = "owner"} : ({{token}}, {{tokens}}) -> ()
                func.call @append(%list, %token) : ({{list}}, {{token}}) -> ()
                return %tokens : {{tokens}}
              }
              func.func @href(%tokens: {{tokens}}, %name: !tsnet.string) -> !tsnet.string {
                %links = "tsnet.clr_record_read"(%tokens) {field = "links"} : ({{tokens}}) -> {{links}}
                %link = "tsnet.clr_record_map_read"(%links, %name) : ({{links}}, !tsnet.string) -> {{link}}
                %href = "tsnet.clr_record_read"(%link) {field = "href"} : ({{link}}) -> !tsnet.string
                return %href : !tsnet.string
              }
              {{copy}}
            }
            """;
        foreach (string pipeline in new[] { "builtin.module()", MlirSession.TypedDefaultPipeline })
        {
            var context = new AssemblyLoadContext("ClassListBases", isCollectible: true);
            try
            {
                var bytes = session.CompileAssembly(source, "ClassListBases", pipeline: pipeline, noDynamic: true);
                var program = context.LoadFromStream(new MemoryStream(bytes)).GetType("Program", true)!;
                var decorated = program.GetMethod("create")!.Invoke(null, null)!;
                var view = program.GetMethod("asList")!;
                var ordinary = (System.Collections.IList)view.Invoke(null, [decorated])!;
                if (decorated.GetType().BaseType != view.ReturnType || !ReferenceEquals(decorated, ordinary) ||
                    ordinary.Count != 1 || ordinary[0] is not {} row ||
                    !ReferenceEquals(decorated, row.GetType().GetField("owner")!.GetValue(row)) ||
                    (string?)program.GetMethod("href")!.Invoke(null, [decorated, "__proto__"]) != "/plain")
                    throw new InvalidOperationException("The CLR list upcast lost the list identity, elements or attached links");
                if (!namedToken)
                {
                    var copied = (System.Collections.IList)program.GetMethod("copy")!.Invoke(null, [ordinary])!;
                    if (ReferenceEquals(ordinary, copied) || copied.GetType() != view.ReturnType ||
                        copied.Count != 1 || !ReferenceEquals(copied[0], row))
                        throw new InvalidOperationException("A list copy must produce an ordinary list sharing the original elements");
                }
            }
            finally { context.Unload(); }
        }

        string wrongBase = source.Replace($"tsnet.class_list_bases = {{Tokens = {list}}}",
            "tsnet.class_list_bases = {Tokens = !tsnet.clr_list<!tsnet.string_array>}", StringComparison.Ordinal);
        try { session.CompileAssembly(wrongBase, "WrongListBase", pipeline: "builtin.module()", noDynamic: true); }
        catch (MlirException error) when (error.Diagnostics.Contains("declared list base", StringComparison.Ordinal))
        {
            return;
        }
        throw new InvalidOperationException("The verifier accepted an upcast to a different CLR list base");
    }

    static void CheckLinkedClasses(MlirSession session)
    {
        const string lexer = """!tsnet.clr_class<"Lexer">""";
        const string tokenizer = """!tsnet.clr_class<"Tokenizer">""";
        const string otherLexer = """!tsnet.clr_class<"OtherLexer">""";
        const string source = $$"""
            module attributes {tsnet.class_layouts = {
              Lexer = !tsnet.clr_record<{tokenizer = {{tokenizer}}}>,
              OtherLexer = !tsnet.clr_record<{tokenizer = {{tokenizer}}}>,
              Tokenizer = !tsnet.clr_record<{owner = {{lexer}}}>
            } } {
              func.func @owner(%child: {{tokenizer}}) -> {{lexer}} {
                %value = "tsnet.clr_record_read"(%child) {field = "owner"} : ({{tokenizer}}) -> {{lexer}}
                return %value : {{lexer}}
              }
              func.func @run() -> i1 {
                %first = "tsnet.clr_record_new"() : () -> {{lexer}}
                %second = "tsnet.clr_record_new"() : () -> {{lexer}}
                %child = "tsnet.clr_record_new"() : () -> {{tokenizer}}
                %initial = func.call @owner(%child) : ({{tokenizer}}) -> {{lexer}}
                %missing = "tsnet.clr_record_missing"() : () -> {{lexer}}
                %initiallyMissing = "tsnet.clr_record_equal"(%initial, %missing) : ({{lexer}}, {{lexer}}) -> i1
                "tsnet.clr_record_write"(%first, %child) {field = "tokenizer"} : ({{lexer}}, {{tokenizer}}) -> ()
                "tsnet.clr_record_write"(%child, %first) {field = "owner"} : ({{tokenizer}}, {{lexer}}) -> ()
                %linked = "tsnet.clr_record_read"(%first) {field = "tokenizer"} : ({{lexer}}) -> {{tokenizer}}
                %owner = func.call @owner(%linked) : ({{tokenizer}}) -> {{lexer}}
                %cycle = "tsnet.clr_record_equal"(%owner, %first) : ({{lexer}}, {{lexer}}) -> i1
                %equal = "tsnet.clr_record_equal"(%owner, %second) : ({{lexer}}, {{lexer}}) -> i1
                %true = arith.constant true
                %different = arith.xori %equal, %true : i1
                %identity = arith.andi %cycle, %different : i1
                %ok = arith.andi %initiallyMissing, %identity : i1
                return %ok : i1
              }
            }
            """;
        foreach (string pipeline in new[] { "builtin.module()", MlirSession.TypedDefaultPipeline })
        {
            var context = new AssemblyLoadContext("LinkedClasses", isCollectible: true);
            try
            {
                var bytes = session.CompileAssembly(source, "LinkedClasses", pipeline: pipeline, noDynamic: true);
                var assembly = context.LoadFromStream(new MemoryStream(bytes));
                var program = assembly.GetType("Program", true)!;
                var run = program.GetMethod("run")!.CreateDelegate<Func<bool>>();
                if (!run()) throw new InvalidOperationException("Class links lost their initial value or reference identity");
                var owner = program.GetMethod("owner")!;
                var tokenizerType = owner.GetParameters()[0].ParameterType;
                if (owner.ReturnType.GetField("tokenizer")!.FieldType != tokenizerType ||
                    tokenizerType.GetField("owner")!.FieldType != owner.ReturnType ||
                    assembly.GetTypes().Count(t => t.GetField("tokenizer") != null) != 2)
                    throw new InvalidOperationException("Linked fields did not use distinct CLR class types");
            }
            finally { context.Unload(); }
        }

        string invalid = source.Replace($"%second = \"tsnet.clr_record_new\"() : () -> {lexer}",
                $"%second = \"tsnet.clr_record_new\"() : () -> {otherLexer}", StringComparison.Ordinal)
            .Replace($"(%owner, %second) : ({lexer}, {lexer})", $"(%owner, %first) : ({lexer}, {lexer})", StringComparison.Ordinal)
            .Replace($"(%child, %first) {{field = \"owner\"}} : ({tokenizer}, {lexer})",
                $"(%child, %second) {{field = \"owner\"}} : ({tokenizer}, {otherLexer})", StringComparison.Ordinal);
        try { session.CompileAssembly(invalid, "WrongLinkedClass", pipeline: "builtin.module()", noDynamic: true); }
        catch (MlirException error) when (error.Diagnostics.Contains("value type must match a field", StringComparison.Ordinal))
        {
            return;
        }
        throw new InvalidOperationException("The verifier accepted a different class with the same fields");
    }

    static void CheckDelegates(MlirSession session)
    {
        const string record = "!tsnet.clr_record<{value = f64}>";
        const string binary = "!tsnet.clr_delegate<(" + record + ", f64) -> f64>";
        const string action = "!tsnet.clr_delegate<(" + record + ", f64) -> ()>";
        const string source = $$"""
            module {
              func.func private @add(%entry: {{record}}, %extra: f64) -> f64 {
                %value = "tsnet.clr_record_read"(%entry) {field = "value"} : ({{record}}) -> f64
                %result = arith.addf %value, %extra : f64
                return %result : f64
              }
              func.func private @subtract(%entry: {{record}}, %extra: f64) -> f64 {
                %value = "tsnet.clr_record_read"(%entry) {field = "value"} : ({{record}}) -> f64
                %result = arith.subf %value, %extra : f64
                return %result : f64
              }
              func.func private @write(%entry: {{record}}, %value: f64) {
                "tsnet.clr_record_write"(%entry, %value) {field = "value"} : ({{record}}, f64) -> ()
                return
              }
              func.func private @invoke(%callback: {{binary}}, %entry: {{record}}, %extra: f64) -> f64 {
                %result = "tsnet.clr_delegate_call"(%callback, %entry, %extra) : ({{binary}}, {{record}}, f64) -> f64
                return %result : f64
              }
              func.func @run(%negate: i1) -> f64 {
                %entry = "tsnet.clr_record_new"() : () -> {{record}}
                %set = "tsnet.clr_delegate"() {callee = @write} : () -> {{action}}
                %six = arith.constant 6.0 : f64
                "tsnet.clr_delegate_call"(%set, %entry, %six) : ({{action}}, {{record}}, f64) -> ()
                %plus = "tsnet.clr_delegate"() {callee = @add} : () -> {{binary}}
                %minus = "tsnet.clr_delegate"() {callee = @subtract} : () -> {{binary}}
                %select = arith.select %negate, %minus, %plus : {{binary}}
                %index = arith.constant 0 : index
                %local = "tsnet.local"() : () -> memref<1x{{binary}}>
                memref.store %select, %local[%index] : memref<1x{{binary}}>
                %callback = memref.load %local[%index] : memref<1x{{binary}}>
                %two = arith.constant 2.0 : f64
                %result = func.call @invoke(%callback, %entry, %two) : ({{binary}}, {{record}}, f64) -> f64
                return %result : f64
              }
            }
            """;
        foreach (string pipeline in new[] { "builtin.module()", MlirSession.DefaultPipeline })
        {
            var context = new AssemblyLoadContext("TypedDelegates", isCollectible: true);
            try
            {
                var bytes = session.CompileAssembly(source, "TypedDelegates", pipeline: pipeline, noDynamic: true);
                var assembly = context.LoadFromStream(new MemoryStream(bytes));
                var run = assembly.GetType("Program", true)!.GetMethod("run")!.CreateDelegate<Func<bool, double>>();
                if (run(false) != 8 || run(true) != 4)
                    throw new InvalidOperationException("Typed delegates did not dispatch or preserve the write");
            }
            finally { context.Unload(); }
        }
        RejectNative(source.Replace("callee = @add", "callee = @write", StringComparison.Ordinal), "matching signature");
        RejectNative(source.Replace($"(%callback, %entry, %extra) : ({binary}, {record}, f64)",
                           $"(%callback, %entry) : ({binary}, {record})", StringComparison.Ordinal),
            "matching the delegate signature");
        RejectNative("""
            module {
              func.func private @read(%list: !tsnet.clr_record_list<{value = f64}>) { return }
              func.func @run(%list: !tsnet.clr_record_list<{other = f64}>) {
                %callback = "tsnet.clr_delegate"(%list) {callee = @read}
                  : (!tsnet.clr_record_list<{other = f64}>) -> !tsnet.clr_delegate<() -> ()>
                return
              }
            }
            """, "matching signature");

        void RejectNative(string text, string diagnostic)
        {
            try
            {
                session.CompileAssembly(text, "InvalidDelegate", pipeline: "builtin.module()", noDynamic: true);
            }
            catch (MlirException error) when (error.Diagnostics.Contains(diagnostic, StringComparison.Ordinal))
            {
                return;
            }
            throw new InvalidOperationException("Invalid delegate passed the MLIR verifier");
        }
    }
}
