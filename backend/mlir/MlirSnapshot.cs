using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace Tsnet.Mlir;

public sealed record MlirSnapshotMetrics(int Bytes, double ExportMilliseconds,
    double CopyMilliseconds, double DeserializeMilliseconds);
public sealed record MlirSnapshotResult(MlirModuleSnapshot Module, MlirSnapshotMetrics Metrics);

// These records are immutable copies of verified MLIR for assembly emission.
// Optimizations stay in MLIR; no native handle survives deserialization.
public sealed record MlirModuleSnapshot
{
    public required int Version { get; init; }
    public required int IndexBits { get; init; }
    public required ImmutableArray<MlirNamedAttribute> Attributes { get; init; }
    public required ImmutableArray<MlirFunction> Functions { get; init; }
    public ImmutableArray<MlirRecordField> ClassLayouts { get; init; } = [];
    public ImmutableArray<MlirRecordField> ClassListBases { get; init; } = [];
}
public sealed record MlirFunction
{
    public required string NameHex { get; init; }
    public required string Visibility { get; init; }
    public required ImmutableArray<MlirType> Inputs { get; init; }
    public required ImmutableArray<MlirType> Outputs { get; init; }
    public required ImmutableArray<MlirBlock> Blocks { get; init; }
    public required ImmutableArray<MlirNamedAttribute> Attributes { get; init; }
}
public sealed record MlirBlock
{
    public required int Id { get; init; }
    public required ImmutableArray<MlirValue> Arguments { get; init; }
    public required ImmutableArray<MlirOperation> Operations { get; init; }
}
public sealed record MlirValue
{
    public required int Id { get; init; }
    public required MlirType Type { get; init; }
}
public sealed record MlirOperation
{
    public required string Name { get; init; }
    public MlirSourceLocation? Source { get; init; }
    public required ImmutableArray<int> Operands { get; init; }
    public required ImmutableArray<MlirValue> Results { get; init; }
    public required ImmutableArray<MlirNamedAttribute> Attributes { get; init; }
    public required ImmutableArray<MlirSuccessor> Successors { get; init; }
    public required ImmutableArray<MlirRegion> Regions { get; init; }
}
public sealed record MlirSourceLocation(string FileHex, int Line, int Column);
public sealed record MlirRegion
{
    public required ImmutableArray<MlirBlock> Blocks { get; init; }
}
public sealed record MlirSuccessor
{
    public required int Block { get; init; }
    public required ImmutableArray<int> Arguments { get; init; }
}
public sealed record MlirNamedAttribute
{
    public required string NameHex { get; init; }
    public required MlirAttribute Value { get; init; }
}
public sealed record MlirAttribute
{
    public required string Kind { get; init; }
    public string? Hex { get; init; }
    public string? DisplayHex { get; init; }
    public int Width { get; init; }
    public MlirType? Type { get; init; }
    public ImmutableArray<int> Integers { get; init; }
}
public sealed record MlirType
{
    public required string Kind { get; init; }
    public int Width { get; init; }
    public string? Signedness { get; init; }
    public ImmutableArray<long> Shape { get; init; }
    public MlirType? Element { get; init; }
    public bool IdentityLayout { get; init; }
    public bool DefaultMemorySpace { get; init; }
    public string? NamespaceHex { get; init; }
    public string? DataHex { get; init; }
    public string? DisplayHex { get; init; }
    public ImmutableArray<MlirRecordField> Fields { get; init; }
    public ImmutableArray<MlirType> Inputs { get; init; }
    public ImmutableArray<MlirType> Outputs { get; init; }
}

public sealed record MlirRecordField(string NameHex, MlirType Type);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(MlirModuleSnapshot))]
internal partial class SnapshotJsonContext : JsonSerializerContext;
