using System.Diagnostics;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.Loader;
using Tsnet.Mlir;

static class SourceLocations
{
    internal static void Check()
    {
        var locations = new (string Name, string Location, string? File, int Line, int Column)[] {
            ("file", "\"first.ts\":7:3", "first.ts", 7, 3),
            ("named", "\"expression\"(\"second.ts\":11:5)", "second.ts", 11, 5),
            ("callsite", "callsite(\"callee.ts\":13:2 at \"caller.ts\":29:9)", "callee.ts", 13, 2),
            ("fused", "fused[unknown, \"same.ts\":17:4, \"name\"(\"same.ts\":17:4)]", "same.ts", 17, 4),
            ("conflict", "fused[\"a.ts\":1:1, \"b.ts\":2:2]", null, 0, 0),
            ("nested_conflict", "fused[\"a.ts\":1:1, fused[\"a.ts\":1:1, \"b.ts\":2:2]]", null, 0, 0),
            ("unknown", "unknown", null, 0, 0),
            ("zero_line", "\"invalid.ts\":0:1", null, 0, 0),
            ("large_line", "\"invalid.ts\":4294967295:1", null, 0, 0),
            ("hidden_line", "\"invalid.ts\":16707566:1", null, 0, 0),
            ("last_line", "\"last.ts\":16707565:1", "last.ts", 16707565, 1),
            ("zero_column", "\"column.ts\":19:0", "column.ts", 19, 1),
            ("large_column", "\"column.ts\":19:4294967295", "column.ts", 19, 65533),
            ("unicode", "\"\\E9\\9B\\AA.ts\":23:6", "\u96ea.ts", 23, 6),
            ("invalid_utf8", "\"\\FF.ts\":1:1", null, 0, 0),
            ("nul_file", "\"bad\\00.ts\":1:1", null, 0, 0),
        };
        string Call(string value, string result, string loc) =>
            $"%{result} = func.call @probe(%{value}) : (!tsnet.value) -> !tsnet.value loc({loc})";
        string source = "module { func.func private @probe(!tsnet.value) -> !tsnet.value\n" +
            string.Join('\n', locations.Select(x => $"func.func @{x.Name}(%v: !tsnet.value) -> !tsnet.value {{ {Call("v", "r", x.Location)} return %r : !tsnet.value }}")) +
            $"\nfunc.func @transitions(%v: !tsnet.value) -> !tsnet.value {{ {Call("v", "a", "\"first.ts\":7:3")} {Call("a", "b", "\"second.ts\":11:5")} return %b : !tsnet.value }}" +
            $"\nfunc.func private @callee(%v: !tsnet.value) -> !tsnet.value {{ {Call("v", "r", "\"inlined.ts\":31:8")} return %r : !tsnet.value }}" +
            "\nfunc.func @inlined(%v: !tsnet.value) -> !tsnet.value { %r = func.call @callee(%v) : (!tsnet.value) -> !tsnet.value loc(\"caller.ts\":37:9) return %r : !tsnet.value }\n" +
            """
            func.func @protected(%v: !tsnet.value) -> !tsnet.value {
              %result:2 = "tsnet.try"() ({
                %r = func.call @probe(%v) : (!tsnet.value) -> !tsnet.value loc("body.ts":41:4)
                %zero = arith.constant 0 : i32
                "tsnet.yield"(%zero,%r) : (i32,!tsnet.value) -> ()
              }) : () -> (i32,!tsnet.value) loc("region.ts":91:2)
              return %result#1 : !tsnet.value
            }
            }
            """;
        using var session = new MlirSession();
        var bindings = new Dictionary<string, MlirExternalBinding> { ["probe"] = new("Tsnet.Runtime", "", "Js", "ResolveThis") };
        string plain = source;
        foreach (var location in locations) plain = plain.Replace($" loc({location.Location})", "");
        foreach (string location in new[] { "\"inlined.ts\":31:8", "\"caller.ts\":37:9", "\"body.ts\":41:4", "\"region.ts\":91:2" })
            plain = plain.Replace($" loc({location})", "");
        foreach (bool debug in new[] { false, true })
        foreach (string pipeline in new[] { "builtin.module()", MlirSession.DefaultPipeline }) {
            byte[] bytes = session.CompileAssembly(source, "SourceLocations", bindings, pipeline, debug: debug);
            using var pe = new PEReader(new MemoryStream(bytes));
            using var provider = pe.ReadEmbeddedPortablePdbDebugDirectoryData(pe.ReadDebugDirectory().Single(x => x.Type == DebugDirectoryEntryType.EmbeddedPortablePdb));
            var metadata = pe.GetMetadataReader();
            var pdb = provider.GetMetadataReader();
            var methods = metadata.MethodDefinitions.ToDictionary(h => metadata.GetString(metadata.GetMethodDefinition(h).Name));
            using var plainPe = new PEReader(new MemoryStream(session.CompileAssembly(plain, "WithoutLocations", bindings, pipeline)));
            var plainMetadata = plainPe.GetMetadataReader();
            foreach (var handle in metadata.MethodDefinitions) {
                var method = metadata.GetMethodDefinition(handle);
                var other = plainMetadata.GetMethodDefinition(handle);
                if (method.RelativeVirtualAddress == 0) continue;
                if (!pe.GetMethodBody(method.RelativeVirtualAddress).GetILBytes()!.SequenceEqual(plainPe.GetMethodBody(other.RelativeVirtualAddress).GetILBytes()!))
                    throw new Exception("Source metadata changed executable IL");
            }
            (string File, int Line, int Column, int Offset)[] Points(string name)
            {
                try { return pdb.GetMethodDebugInformation(methods[name]).GetSequencePoints()
                    .Select(p => (pdb.GetString(pdb.GetDocument(p.Document).Name), p.StartLine, p.StartColumn, p.Offset)).ToArray(); }
                catch (BadImageFormatException error) { throw new Exception($"Invalid sequence points for {name}: {Convert.ToHexString(pdb.GetBlobBytes(pdb.GetMethodDebugInformation(methods[name]).SequencePointsBlob))}", error); }
            }
            foreach (var expected in locations) {
                var points = Points(expected.Name);
                if (expected.File == null) {
                    if (points.Length != 0) throw new Exception($"Invented source location: {expected.Name}");
                    continue;
                }
                if (points.Length != 1) throw new Exception($"Source point count for {expected.Name} ({pipeline}): {string.Join("; ", points)}");
                var point = points[0];
                if ((point.File, point.Line, point.Column) != (expected.File, expected.Line, expected.Column))
                    throw new Exception($"Incorrect source location: {expected.Name}");
                byte[] il = pe.GetMethodBody(metadata.GetMethodDefinition(methods[expected.Name]).RelativeVirtualAddress).GetILBytes()!;
                bool localLoad = il[point.Offset] is >= 0x06 and <= 0x09 or 0x11 ||
                    il[point.Offset] == 0xfe && il[point.Offset + 1] == 0x0c;
                if (point.Offset != 2 || !localLoad)
                    throw new Exception("Sequence point did not precede the operation's first load");
            }
            var transitions = Points("transitions");
            if (transitions.Length != 2 || transitions[0].File != "first.ts" || transitions[1].File != "second.ts" || transitions[0].Offset >= transitions[1].Offset)
                throw new Exception("Document transition or sequence point offsets lost");
            var inline = Points("inlined");
            if (inline.Single().File != (pipeline == MlirSession.DefaultPipeline ? "inlined.ts" : "caller.ts"))
                throw new Exception("Inlining lost the callee source location");
            var protectedPoints = Points("protected");
            if (protectedPoints.Length != 2 || protectedPoints[0].File != "body.ts" || protectedPoints[0].Offset < 2 ||
                protectedPoints[1].File != "region.ts" || protectedPoints[1].Offset <= protectedPoints[0].Offset)
                throw new Exception($"A region's label-only opening replaced its nested operation location ({pipeline}): {string.Join("; ", protectedPoints)}");
            var context = new AssemblyLoadContext("source locations", isCollectible: true);
            try {
                Assembly assembly = context.LoadFromStream(new MemoryStream(bytes));
                DebuggableAttribute? attribute = assembly.GetCustomAttribute<DebuggableAttribute>();
                if (debug ? attribute is not { IsJITOptimizerDisabled: true, IsJITTrackingEnabled: true } : attribute != null)
                    throw new Exception($"Unexpected managed debugging flags for debug={debug}");
                Type type = assembly.GetType("Program", true)!;
                if ((string)type.GetMethod("transitions")!.Invoke(null, ["value"])! != "value") throw new Exception("Source metadata changed execution");
            } finally { context.Unload(); }
        }
        Console.WriteLine("PASS MLIR source locations, embedded PDB offsets, documents and inlining");
    }
}
