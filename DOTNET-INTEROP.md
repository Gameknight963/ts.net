# .NET interop checklist

The goal is to consume public .NET APIs from TypeScript and publish libraries
that ordinary C# projects can use. Preserve CLR types through signatures,
storage and calls. Diagnose unsupported signatures and ambiguous overloads.

**Import** means TypeScript uses an existing assembly. **Export** means a .NET
caller uses a ts.net assembly. **Tested** covers only the specific case named.
**Partial** means gaps remain. **Open** means there is no supported interop path
yet. A dash means the direction does not apply. TypeScript-only features do
not count as CLR interop.

## Assemblies and tools

| Capability | Import | Export | Coverage and remaining work |
|---|---|---|---|
| Explicit DLL references | Tested | Tested | Repeated `-r` / `--reference`, C# project referencing a ts.net DLL |
| Namespace and type names | Partial | Partial | Named, renamed and wildcard imports work. Import global classes from `dotnet:` and nested classes from their containing type, e.g. `dotnet:Example.Library`. Cover escaped names and collisions. |
| Assembly resolution | Partial | Partial | Match metadata identities. Handle forwarders, transitive dependencies, version conflicts and aliases. |
| TypeScript declarations | Tested | Tested | Use `--emit-reference-types refs.d.ts` with DLL references or set `TsnetReferenceTypes` in .esproj. Add a positional library DLL to publish only its declarations. `dotnet pack` includes `types/<AssemblyName>.d.ts`. `test-esproj.ps1` checks these with dependency declarations and `frontend/dotnet.d.ts` under strict TypeScript, then executes C# and TypeScript consumers. |
| Library initialization | - | Tested | The first export call or executable entry runs the bundled module body once in dependency order. [State](tests/dotnet-exports/state.ts) tests concurrent callers, reentry and shared mutations across export classes. [A cycle](tests/dotnet-exports/state-cycle.ts) reads an uninitialized binding and the CLR caches the failure as TypeInitializationException. |
| MSBuild and Visual Studio | Tested | Tested | .esproj builds resolve C# ProjectReference outputs, DLL HintPaths and adjacent managed dependencies. C# can reference an .esproj with `ReferenceOutputAssembly="true"`. `test-esproj.ps1` checks design-time declaration refresh from existing DLLs, missing dependencies and reference removal. |
| NuGet and deployment | Tested | Tested | `test-esproj.ps1` checks direct and transitive PackageReference dependencies, ref and lib selection, clean, and ASP.NET Core FrameworkReference resolution. C# and TypeScript package consumers run against installed shared frameworks. Unknown frameworks produce NETSDK1073. |
| Diagnostics | Partial | Partial | Explain omitted members and ambiguous signatures with the assembly, member and unsupported type. |

## Types and storage

| Capability | Import | Export | Coverage and remaining work |
|---|---|---|---|
| Scalar signatures | Tested | Tested | `int` maps to Int32, `number` and `double` to Double, `boolean` to Boolean and `string` to String. |
| Other scalars | Partial | Partial | `byte`, `sbyte`, `short` and `ushort` preserve CLR signatures and narrow unchecked on assignment, calls and returns. [Char](tests/dotnet-exports/vector-imports.ts) uses a numeric UTF-16 code unit with distinct CLR signatures, arrays and defaults. [Single](tests/dotnet-exports/vectors.ts) uses `float` with rounding on assignment, calls and returns. [UInt32](tests/dotnet-exports/vector-imports.ts) uses `uint` with unsigned division, remainder, arrays and enum reads. [Int64 and UInt64](tests/dotnet-exports/wide-integers.ts) use `long` and `ulong` bigint aliases. [C#](tests/dotnet-exports/WideNumbers.cs) checks arithmetic, overflow, faults and unsigned IL. [TypeScript](tests/dotnet-exports/wide-imports.ts) checks exact constants and calls above 2^53. Native integers use `nint` and `nuint` on 64-bit targets. Tests cover overloads, arrays, pointers and [Interlocked.Exchange](tests/dotnet-exports/framework.ts) with a native integer reference. [Half and Decimal](tests/dotnet-exports/framework.ts) use CLR struct signatures, checked from [C#](tests/dotnet-exports/Consumer.cs) with fractional values and decimal precision above 2^53. |
| Object, dynamic and nullability | Open | Open | Object identity, boxing, casts, nullable annotations, Nullable<T> and rules for undefined |
| Reference classes | Partial | Open | Import public non-generic classes, including nested and global types. Export TypeScript classes with real CLR constructors and members. |
| Imported references in locals and signatures | Partial | Partial | [Typed locals and module bindings](tests/dotnet-exports/instances.ts) support delayed `let` assignment, reassignment, reference equality and aliases. C# can pass a class instance into a TypeScript export and observe mutations. Hoisted `var` references support reads through functions before initialization and writes before declaration. Cover local captures and repeated module declarations. |
| Structs and ref structs | Partial | Partial | [Non-generic structs](tests/dotnet-exports/structs.ts) support value copies, constructors, fields, properties, calls on locals and ref inputs, defensive copies on readonly inputs, arrays and constrained generic arguments. [C#](tests/dotnet-exports/Vectors.cs) verifies mutations and direct calls. Nested fields, static fields and vector elements use managed addresses. Tests check readonly fields and bounds checks before argument side effects. Cover publishing struct definitions, layout, ref structs, spans and escape checks. |
| Enums | Partial | Partial | .NET enum constants, flags, optional arguments, properties, generic calls and exported signatures support Int32 and smaller integer backings. [UInt32 enums](tests/dotnet-exports/reference-vectors.ts) preserve high bits through arrays, comparisons and exported signatures. Int64 and UInt64 enums expose branded bigint members. [C#](tests/dotnet-exports/Vectors.cs) verifies their exact enum signatures, constants and array writes. Cover publishing TypeScript enum definitions. |
| Inheritance and virtual dispatch | Partial | Open | Imported classes support inherited members, upcasts, virtual and abstract dispatch, and static and instance overloads. Hiding an incompatible property blocks the base upcast. Cover generic bases, base calls and protected access. |
| Interfaces | Partial | Open | Non-generic imported interfaces support inheritance, upcasts, properties, explicit implementations and default methods. Public and explicit methods can return different types. Cover explicit member visibility, property conflicts, generic interfaces and static abstract members. |
| Generic methods | Partial | Partial | Unconstrained parameters, multiple type arguments, forwarding and [explicit and inferred array arguments](tests/dotnet-exports/vector-imports.ts) work. [Generic array elements](tests/dotnet-exports/math.ts) support typed loads, stores and inference across vector, rectangular and jagged inputs. Imported methods check class, struct, base, interface and constructor constraints. [Exports](tests/dotnet-exports/reference-vectors.ts) preserve base class and interface constraints through forwarding. Class-constrained bodies access fields, properties and virtual methods. [Interface calls](tests/dotnet-exports/Vectors.cs) preserve mutable struct receivers and argument order, including generic locals and reassignment during calls. Cover constructed constraints, remaining inference cases and generic bodies. |
| Generic types | Open | Open | Open and constructed classes, structs and interfaces, nested instantiations, constraints and variance |
| Arrays and tuples | Partial | Partial | [Imports](tests/dotnet-exports/vector-imports.ts) and [exports](tests/dotnet-exports/vectors.ts) use `Vector<T>` for fixed-length signed and unsigned 8-bit, 16-bit, 32-bit and [64-bit integers](tests/dotnet-exports/wide-imports.ts), Char, Single, Double, Boolean, String, [enum and reference arrays](tests/dotnet-exports/reference-vectors.ts). Nested vectors represent jagged arrays. `RectangularArray<T, Rank>` preserves rectangular dimensions, including mixed shapes such as `int[][,]` and `int[,][]`. [C#](tests/dotnet-exports/Vectors.cs) checks identity, reassignment, overflow, bounds and covariant stores under both tiered and fully optimized execution. Cover other elements, ValueTuple and element names. |
| Collections and iteration | Partial | Open | [Framework tests](tests/dotnet-exports/framework.ts) cover StringCollection, numeric indexers and explicit GetEnumerator/MoveNext calls. Cover generic collections, automatic enumeration, disposal and async enumeration. |

## Members and calls

| Capability | Import | Export | Coverage and remaining work |
|---|---|---|---|
| Static methods | Partial | Partial | Direct calls and public synchronous `@dotnet` functions work for supported signatures. C# calls both `MyLib.Numbers.select` overloads from separate TypeScript modules. Duplicate signatures differing only in return type fail. Cover visibility and parameter attributes. |
| Explicit void returns | Tested | Tested | [change](tests/dotnet-exports/instances.ts) calls a CLR void method and returns to [C#](tests/dotnet-exports/Consumer.cs). Covers fallthrough, early return and side effects in a return expression. |
| Constructors and instance methods | Partial | Open | Construction, chaining and direct calls work. Cover inherited members, constructor chaining and access rules. |
| Instance properties and fields | Partial | Open | Get, set, readonly checks, compound writes and increments work. [VolatileFields](tests/dotnet-exports/VolatileFields.cs) checks mutations, required field modifiers and volatile IL prefixes. [Initializers](tests/dotnet-exports/initializers.ts) covers trailing object literals for init-only and required members, inheritance, evaluation order and constructors that set required members. Ref returns remain open. |
| Static properties and fields | Partial | Open | Named and wildcard namespace imports support static accessors, mutable fields, volatile reads and writes, readonly reads and compound updates. Cover static interface members and generic types. |
| Literal constants | Partial | Open | Inline public Int32, UInt32 and smaller integers, supported enums, Char, Single, Double, Boolean and String constants from metadata. [Null constants](tests/dotnet-exports/instances.ts) have the literal type `null` even for object and class fields. Cover remaining numeric types. |
| Indexers | Tested | Open | [Overloads](tests/dotnet-exports/overloads.ts) checks Int32 and Double keys with reads, writes and updates. When results differ, use an explicit numeric key type or call get_Item. Reject writes to a read-only overload. [Constrained parameters](tests/dotnet-exports/reference-vectors.ts) support class and inherited interface indexers, including mutable structs. Use accessor methods for string keys, named indexers and multiple arguments. |
| Overload resolution | Tested | Tested | Exports distinguish generic arity and exact CLR parameters. Imports use numeric annotations, assertions, enums and nested call results for constructors, inherited methods, static calls and expanded params arrays. Plain numbers prefer Double. Strict tsc and the executable tests check numeric overloads returning string and Boolean. |
| Parameter conventions | Partial | Partial | Imported calls support trailing defaults including null strings and class references, [caller information](tests/dotnet-exports/callers.ts) for member, file, line and argument expressions, and [expanded params arrays](tests/dotnet-exports/vector-imports.ts) of supported scalars, references and arrays. Dense literals and typed numeric and string arrays spread into params calls. [Exports](tests/dotnet-exports/defaults.ts) publish trailing scalar literal defaults for C# and TypeScript callers, including [64-bit integer limits](tests/dotnet-exports/wide-integers.ts). Cover named arguments on imported calls, other spread sources and nonconstant defaults. |
| Delegates and events | Open | Open | Method groups, callbacks, captured receivers, delegate identity, subscription and removal |
| Operators and conversions | Open | Open | User-defined operators, checked arithmetic and explicit and implicit conversions |
| Extension methods | Partial | Tested | [TypeScript exports](tests/dotnet-exports/main.ts) with `@dotnet MyLib.Numbers extension` use their first parameter as the receiver. [C#](tests/dotnet-exports/Consumer.cs) checks static and receiver calls, generic identity and assembly, class and method attributes. [Imports](tests/dotnet-exports/extensions.ts) cover class, scalar and generic receivers. The compiler checks [file imports](tests/dotnet-exports/extension-scope.ts) across multiple interfaces and rejects ambiguous calls. Editor declarations expose extensions globally. Overlapping instance names and competing signatures with different results still need scope-aware resolution. |
| Managed references | Partial | Partial | [Ref<T> locals](tests/dotnet-exports/reference-imports.ts) and [ref parameters](tests/dotnet-exports/references.ts) support scalar types, enums, imported classes, arrays and generic method parameters. [C#](tests/dotnet-exports/References.cs) checks aliasing, forwarding and writes before exceptions. In and Out parameters preserve CLR direction and readonly metadata. The compiler checks writes through readonly inputs and assignment on normal return paths. [Constrained calls](tests/dotnet-exports/Vectors.cs) mutate structs passed by reference in place and use defensive copies for readonly inputs. [Framework calls](tests/dotnet-exports/framework.ts) exercise TryParse and Interlocked. Exports can return writable or readonly references to caller storage. C# verifies generic alias selection and readonly return metadata. TypeScript consumes ref and ref readonly results from generic methods and properties. Nested calls cannot return aliases of local storage. Cover other elements and remaining lifetime rules. |
| Unsafe and native APIs | Partial | Partial | [TypeScript](tests/dotnet-exports/pointer-imports.ts) and [C#](tests/dotnet-exports/Pointers.cs) consume [pointer signatures](tests/dotnet-exports/pointers.ts) behind `--allow-unsafe`. Direct CLR loads, stores, indexing and signed offsets support the current numeric primitives, bool and imported enums. [MSBuild](scripts/test-esproj.ps1) checks `TsnetAllowUnsafe` with a framework UTF-8 buffer. Cover remaining unmanaged elements as they become available. Leave pinning, unmanaged function pointers and calling conventions, native imports and custom marshaling to C# for this milestone. |

## Runtime behavior and metadata

| Capability | Import | Export | Coverage and remaining work |
|---|---|---|---|
| Exceptions | Open | Partial | C# observes CLR arithmetic exceptions. Cover typed catch, throw, rethrow, filters, finally and stack locations in both directions. |
| Async and cancellation | Open | Open | Task, Task<T>, ValueTask, awaiters, cancellation tokens, faults and scheduling |
| Resource lifetime | Partial | Open | Explicit IDisposable.Dispose works. Cover IAsyncDisposable, using and cleanup on exceptional exits. |
| Attributes and reflection | Partial | Partial | The compiler reads signatures and C# can inspect emitted names and generic parameters. Cover user attributes, type tokens and reflection APIs. |
| Binary compatibility | Partial | Partial | [Project tests](scripts/test-esproj.ps1) replace C# and TypeScript libraries under unchanged callers. Cover version changes, strong names and incompatible signatures. |

## Acceptance checks for each change

Run [the interop suite](scripts/test-dotnet-exports.ps1) and update this list
alongside the [fixtures](tests/dotnet-exports).

- [ ] Test a C# producer and TypeScript caller, then the reverse where applicable.
- [ ] Compare default and `--no-dynamic` output and run a debug build.
- [ ] Inspect CLR signatures and instructions. Check identity, mutation, evaluation order and failure behavior where observable.
- [ ] Include a rejected example for unsupported or ambiguous declarations.
- [ ] Exercise a framework or third-party library and a separately built consumer before marking a broad category complete.
