# ts.net

ts.net compiles TypeScript to .NET assemblies. It uses Microsoft's TypeScript frontend and MLIR to generate IL.

## Building

Requires .NET 10 SDK, Go 1.27 or newer, and Git. The default backend also requires CMake, a C++17 compiler and the LLVM/MLIR 19.1.7 development libraries.

From the repository root, build the native MLIR bridge, then compile and run [the example](examples/structural.ts).

```powershell
.\scripts\test-mlir-bridge.ps1
.\scripts\build.ps1 -Run
```

The first compiler build downloads the pinned TypeScript frontend source. Pass `-InputFile path\to\main.ts` to `build.ps1` to compile your own program.

Use `-NoOptimize` to disable MLIR optimization passes. To build without MLIR, skip the first command and use `-Backend il` with the second.

Note that `-Backend il` has less features than the MLIR backend and probably will not be updated.

The MLIR backend tries to generate typed CLR code first. Pass `--no-dynamic` to `tsnetc` to reject programs that need the dynamic runtime.

## .NET interop

The MLIR backend supports calling .NET libraries from TypeScript and exporting methods to C#. This example imports `System.Math.Abs` with a reference to `System.Runtime.dll`.

```ts
import type { int } from "dotnet";
import { Abs } from "dotnet:System.Math";

/** @dotnet Example.Numbers */
export function Magnitude(value: int): int {
    return Abs(value);
}
```

In C#, `Example.Numbers.Magnitude(-42)` returns `42`.

Pass `-r path\to\Library.dll` to `tsnetc` for each assembly reference. See the [.NET interop checklist](DOTNET-INTEROP.md) for supported signatures and known limitations.

`.esproj` is supported. The [JSX example](examples/jsx/Article.esproj) imports [Tsnet.targets](build/Tsnet.targets) to build and debug an `.esproj`. Projects can reference other projects and even NuGet packages.

## Current feature completion

**87%** based on the TypeScript checklist below. The score is an estimate.

<details>
<summary>Feature breakdown</summary>

| Feature | Points | Known gaps |
|---|---|---|
| Values and operators | 9 / 10 | Computed deletion of fixed-layout fields and some Symbol protocols. |
| Control flow | 10 / 10 | - |
| Functions | 9 / 10 | Global properties do not alias top-level bindings. Native global bindings are read-only. |
| Objects and arrays | 9 / 10 | General property-definition and object-extensibility APIs are incomplete. |
| Types and generics | 5 / 10 | Missing some runtime type representations. |
| Modules | 4 / 5 | Missing dynamic imports of uncompiled modules. |
| Enums | 5 / 5 | - |
| Classes and inheritance | 14 / 15 | Missing some built-in base classes and complete constructor replacement-object support. |
| Exceptions | 9 / 10 | Stack traces keep CLR formatting and may omit inlined frames. |
| Async | 10 / 10 | [Async .NET exports](DOTNET-INTEROP.md) have separate restrictions. |
| Standard library | 3 / 5 | Some RegExp backreferences with mixed case, repeated captures, and parts of Intl and streams. |

</details>

## Current performance

These benchmarks use the default MLIR backend in Release mode. Times are medians from three fresh processes after warmup, excluding startup and compilation. A result above 1x means ts.net was faster than Node.

| Workload | ts.net | Node | Result |
|---|---:|---:|---:|
| Numeric loop, 20M iterations | 16.44 ms | 76.49 ms | 4.65x |
| Create and call 100K closures stored in an array | 0.9512 ms | 3.103 ms | 3.26x |
| Count flagged bytes in a 64 KiB `Uint8Array` | 0.04204 ms | 0.07494 ms | 1.78x |
| Join 10K integers with commas, 20 times | 1.273 ms | 2.254 ms | 1.77x |
| Attach 10K handlers to one promise and sum their results | 0.7935 ms | 0.8525 ms | 1.07x |
| fflate, compress and extract a ZIP archive 50 times | 139.3 ms | 81.94 ms | 0.59x |
| Serialize 1K three-field records to JSON, 20 times | 2.175 ms | 1.016 ms | 0.47x |
| Create and traverse 100K objects, keeping the array globally | 5.263 ms | 1.312 ms | 0.25x |
| Marked, render 652 Markdown examples with one parser | 32.98 ms | 4.573 ms | 0.14x |

<details>
<summary>All 36 runtime benchmarks</summary>

| Workload | ts.net | Node | Result |
|---|---:|---:|---:|
| `copyWithin`, 1K copies of 5K elements in a 10K array | 0.6098 ms | 263.5 ms | 432.08x |
| Construct 100K objects with a numeric argument and sum their field | 0.0789 ms | 2.155 ms | 27.31x |
| Create and traverse 100K objects in a local array | 0.07034 ms | 1.808 ms | 25.70x |
| `Map.forEach`, 10 passes over 10K entries | 0.07172 ms | 0.6335 ms | 8.83x |
| `Set.forEach`, 10 passes over 10K values | 0.07014 ms | 0.6127 ms | 8.74x |
| Call 100K prebuilt closures stored in an array | 0.07081 ms | 0.3976 ms | 5.61x |
| Insert and read 10K `Map` entries, then delete even keys | 0.1341 ms | 0.6632 ms | 4.94x |
| Numeric loop, 20M iterations | 16.44 ms | 76.49 ms | 4.65x |
| Create 100K three-field tokens and sum string lengths | 0.3731 ms | 1.644 ms | 4.41x |
| Create and call 100K closures stored in an array | 0.9512 ms | 3.103 ms | 3.26x |
| Copy between two `Uint16Array` buffers with masked indices, 20 passes | 0.2498 ms | 0.6328 ms | 2.53x |
| Combine overlapping three-byte windows in a 64 KiB `Uint8Array` | 0.04824 ms | 0.1077 ms | 2.23x |
| Create and read 200K arrays of strings and numbers | 0.3134 ms | 0.6866 ms | 2.19x |
| Count flagged bytes in a 64 KiB `Uint8Array` | 0.04204 ms | 0.07494 ms | 1.78x |
| Join 10K integers with commas, 20 times | 1.273 ms | 2.254 ms | 1.77x |
| Filter 100K tokens through a callback returning a token or undefined | 0.1487 ms | 0.257 ms | 1.73x |
| Write and read an object field on 100K instances | 0.2585 ms | 0.3866 ms | 1.50x |
| Switch on a string, 200K iterations | 0.4362 ms | 0.6051 ms | 1.39x |
| Create 10K instances and call two private methods on each | 0.04658 ms | 0.06422 ms | 1.38x |
| Write a string field on 100K instances and sum its length | 0.1473 ms | 0.2015 ms | 1.37x |
| Copy 1K records with nested arrays using map and spread, 50 passes | 0.8912 ms | 1.171 ms | 1.31x |
| Write 16,384 `number[]` elements, 20 passes | 0.1553 ms | 0.2013 ms | 1.30x |
| Attach 10K handlers to one promise and sum their results | 0.7935 ms | 0.8525 ms | 1.07x |
| Sum a field on eight records, 25K passes | 0.1415 ms | 0.1517 ms | 1.07x |
| Write 16,384 `Uint32Array` elements, 20 passes | 0.1726 ms | 0.1753 ms | 1.02x |
| Read a numeric field through a method on 100K instances | 0.07235 ms | 0.07165 ms | 0.99x |
| Add a captured number, 100K calls | 0.06946 ms | 0.06321 ms | 0.91x |
| Pass an object and a number to a callback 100K times | 0.07084 ms | 0.0635 ms | 0.90x |
| Read an inherited property 100K times | 0.07072 ms | 0.06266 ms | 0.89x |
| Read three bytes through a closure, 100K calls | 0.155 ms | 0.1325 ms | 0.85x |
| fflate, compress and extract a ZIP archive 50 times | 139.3 ms | 81.94 ms | 0.59x |
| Serialize 1K three-field records to JSON, 20 times | 2.175 ms | 1.016 ms | 0.47x |
| Construct and traverse 100K instances with string arguments | 4.04 ms | 1.378 ms | 0.34x |
| Create and traverse 100K objects, keeping the array globally | 5.263 ms | 1.312 ms | 0.25x |
| Marked, render 652 Markdown examples with one parser | 32.98 ms | 4.573 ms | 0.14x |
| Read 60K properties from a mix of class instances, object literals and arrays | 0.8142 ms | 0.05001 ms | 0.06x |

</details>

<details>
<summary>C# comparisons</summary>

| Workload | ts.net | C# |
|---|---:|---:|
| `copyWithin`, 1K copies of 5K elements in a 10K array | 0.6098 ms | 0.6001 ms |
| Construct 100K objects with a numeric argument and sum their field | 0.0789 ms | 0.2688 ms |
| Create and traverse 100K objects in a local array | 0.07034 ms | 2.238 ms |
| `Map.forEach`, 10 passes over 10K entries | 0.07172 ms | 0.08896 ms |
| `Set.forEach`, 10 passes over 10K values | 0.07014 ms | 0.07131 ms |
| Call 100K prebuilt closures stored in an array | 0.07081 ms | 0.1033 ms |
| Insert and read 10K `Map` entries, then delete even keys | 0.1341 ms | 0.2827 ms |
| Create 100K three-field tokens and sum string lengths | 0.3731 ms | 2.435 ms |
| Create and call 100K closures stored in an array | 0.9512 ms | 14.32 ms |
| Copy between two `Uint16Array` buffers with masked indices, 20 passes | 0.2498 ms | 0.1638 ms |
| Combine overlapping three-byte windows in a 64 KiB `Uint8Array` | 0.04824 ms | 0.05994 ms |
| Create and read 200K arrays of strings and numbers | 0.3134 ms | 1.125 ms |
| Count flagged bytes in a 64 KiB `Uint8Array` | 0.04204 ms | 0.0242 ms |
| Join 10K integers with commas, 20 times | 1.273 ms | 12 ms |
| Filter 100K tokens through a callback returning a token or undefined | 0.1487 ms | 0.1239 ms |
| Write and read an object field on 100K instances | 0.2585 ms | 0.2309 ms |
| Switch on a string, 200K iterations | 0.4362 ms | 0.7617 ms |
| Create 10K instances and call two private methods on each | 0.04658 ms | 0.05478 ms |
| Write a string field on 100K instances and sum its length | 0.1473 ms | 0.1294 ms |
| Copy 1K records with nested arrays using map and spread, 50 passes | 0.8912 ms | 0.927 ms |
| Write 16,384 `number[]` elements, 20 passes | 0.1553 ms | 0.1551 ms |
| Attach 10K handlers to one promise and sum their results | 0.7935 ms | 1.289 ms |
| Sum a field on eight records, 25K passes | 0.1415 ms | 0.1417 ms |
| Write 16,384 `Uint32Array` elements, 20 passes | 0.1726 ms | 0.1891 ms |
| Read a numeric field through a method on 100K instances | 0.07235 ms | 0.07139 ms |
| Add a captured number, 100K calls | 0.06946 ms | 0.0698 ms |
| Pass an object and a number to a callback 100K times | 0.07084 ms | 0.07083 ms |
| Read an inherited property 100K times | 0.07072 ms | 0.071 ms |
| Read three bytes through a closure, 100K calls | 0.155 ms | 0.211 ms |
| Construct and traverse 100K instances with string arguments | 4.04 ms | 3.568 ms |
| Create and traverse 100K objects, keeping the array globally | 5.263 ms | 9.494 ms |
| Read 60K properties from a mix of class instances, object literals and arrays | 0.8142 ms | 0.04239 ms |

</details>

[Benchmark suite](tests/codegen-quality) · [C# sources](tests/codegen-quality/References.cs) · [Historical direct IL results](https://github.com/Gameknight963/ts.net/blob/91696ae211a01655862c5642be7f27cac9346a3e/README.md#current-performance)

### Compilation times

Medians of seven runs, including compiler startup. The precompiled column uses a ReadyToRun build of `tsnetc` (`-PrecompileCompiler`).

| Source | tsnetc | Precompiled tsnetc | tsc |
|---|---|---|---|
| Small numeric benchmark | 1.126 s | 588.2 ms | 116.6 ms |
| 5,000 variables | 14.01 s | 13.62 s | 156.7 ms |
| 500 functions with object parameters | 2.980 s | 2.480 s | 163.2 ms |

(tsc runs with `--skipDefaultLibCheck` and `--singleThreaded`)

Measured December 27, 2026 on a Ryzen 9 3900X, Windows x64, Node 25.9.0, .NET 10, TypeScript 7.0.2
