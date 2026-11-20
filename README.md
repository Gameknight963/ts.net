# ts.net

Work-in-progress TypesScript to IL compiler.

## AI disclaimer

This project has significant portions written by AI. This README is perodically updated by AI to mantain factual accuracy, but reviewed by me to remove slop.

## Building

Reqires .NET 10 SDK, Go 1.27 or newer, and Git.

The first build downloads the pinned Microsoft TypeScript frontend source.

Then run `.\scripts\build.ps1 -Run` to compile and run an example.

## Current feature completion

87%.

<details>

| Feature | Points | Missing support |
|---|---|---|
| Values and operators | 9 / 10 | Computed deletion of fixed-layout fields and some Symbol protocols. |
| Control flow | 10 / 10 | Missing nothing. |
| Functions | 9 / 10 | Global properties do not alias top-level bindings; native global bindings are read-only. |
| Objects and arrays | 9 / 10 | General property-definition and object-extensibility APIs are incomplete. |
| Types and generics | 5 / 10 | Missing some runtime type representations. |
| Modules | 4 / 5 | Missing dynamic imports of uncompiled modules. |
| Enums | 5 / 5 | Missing nothing. |
| Classes and inheritance | 14 / 15 | Missing some built-in base classes and complete constructor replacement-object support. |
| Exceptions | 9 / 10 | Stack traces keep CLR formatting and may omit inlined frames. |
| Async | 10 / 10 | Missing nothing. |
| Standard library | 3 / 5 | Some mixed-case RegExp backreferences and repeated captures; remaining Intl and stream APIs. |

</details>

## Current performance

Runtime performance:

<details>
<summary>Click to expand large table</summary>


| Workload | ts.net | Node | Result | C# (idiomatic) |
|---|---|---|---|---|
| copyWithin, 1K copies of 5K entries in a 10K packed array | 1 ms | 269 ms | 321x | — |
| Positive decimal ranges, 10K cached calls across four locales | 10.81 ms | 578.08 ms | 53.48x | — |
| map with a getter at index 1 and sum, 10 passes over 10K integers from 0-255 | 0.7382 ms | 10.6859 ms | 14.48x | 0.5895 ms (dictionary indexer) |
| Float64Array reduce, 10 sums of 10K values | 0.0938 ms | 1.0139 ms | 10.81x | 0.0702 ms (array loop) |
| Local object spread, 100K two-field copies | 0.095 ms | 1.02 ms | 10.77x | — |
| `Object.keys(value).length`, 100K calls | 0.095 ms | 0.953 ms | 10.05x | — |
| Digital durations, 10K cached calls across four locales | 51.09 ms | 506.65 ms | 9.92x | — |
| Local class with number, string and boolean fields, 100K instances | 0.102 ms | 0.606 ms | 5.92x | — |
| `Object.values(value)`, 100K calls and reads | 1.73 ms | 9.53 ms | 5.51x | — |
| Numeric loop, 20M iterations | 14.58 ms | 75.45 ms | 5.17x | — |
| Computed keys, 100K objects and reads | 5.97 ms | 29.00 ms | 4.86x | — |
| Parse ten JSON arrays of 1K strings, 896 characters per string | 1.624 ms | 7.520 ms | 4.63x | 25.33 ms (`JsonSerializer`) |
| Cached date formatter, 1K daily UTC dates in 2024, Gregorian calendar | 0.312 ms | 1.22 ms | 3.90x | — |
| Gzip-decompress 1,052 bytes into 1 MiB of repeated ASCII A | 1.19 ms | 4.38 ms | 3.68x | — |
| Small integer bases and varying exponents, 1M iterations | 4.07 ms | 13.85 ms | 3.41x | — |
| Sum `charCodeAt` over 100K ASCII characters | 0.0699 ms | 0.2366 ms | 3.38x | 0.0695 ms |
| Call a numeric void method on a record with 16 numeric fields through a helper, 100K calls | 0.0675 ms | 0.2226 ms | 3.30x | 0.0675 ms (class) |
| Call a numeric void class method through a helper, 100K calls | 0.0675 ms | 0.2222 ms | 3.29x | 0.0702 ms (class) |
| Call a numeric void object-literal method through a helper, 100K calls | 0.0675 ms | 0.2222 ms | 3.29x | 0.0675 ms (class) |
| Numeric indexOf on a map result, 1,000 searches through 10K integers | 2.5960 ms | 7.6440 ms | 2.94x | 4.7451 ms (`double[]`), 14.8626 ms (`object[]`) |
| String includes, 1M searches | 11.19 ms | 28.84 ms | 2.58x | — |
| Mixed array, 100K elements and 100 reversals | 3.07 ms | 7.70 ms | 2.51x | — |
| Float64Array every/some/findIndex, 10 full scans each of 10K values | 1.091 ms | 2.711 ms | 2.49x | 0.314 ms (array methods) |
| Cached list formatters, 10K three-element lists across four locales and all types/styles | 4.31 ms | 10.40 ms | 2.41x | — |
| `Object.entries(value)`, 100K calls and reads | 8.09 ms | 16.71 ms | 2.07x | — |
| Map 100K number/string/undefined values with a default parameter and sum | 0.801 ms | 1.65 ms | 2.06x | — |
| Sum `codePointAt` over 100K UTF-16 positions with surrogate pairs | 0.0728 ms | 0.1483 ms | 2.04x | 0.0794 ms |
| Alternate between two class methods through a helper, 100K calls | 0.0696 ms | 0.1406 ms | 2.02x | — |
| map with source-array reads and sum, 10 passes over 10K integers from 0-255 | 0.1420 ms | 0.2822 ms | 1.99x | 0.1716 ms (array loop) |
| String lastIndexOf, 1M searches | 10.07 ms | 19.54 ms | 1.94x | — |
| Numeric callback reading `arguments.length`, 100K calls | 0.261 ms | 0.4974 ms | 1.91x | 0.261 ms (delegates) |
| Gzip-compress 1 MiB of repeated ASCII A | 3.54 ms | 6.71 ms | 1.90x | — |
| map, filter and sum, 10 passes over 10K integers from 0-255 | 0.2562 ms | 0.4705 ms | 1.84x | 0.2192 ms (LINQ) |
| Numeric array, 100K elements and 100 reversals | 4.37 ms | 7.87 ms | 1.80x | — |
| Local function, 2M direct calls | 0.461 ms | 0.825 ms | 1.79x | — |
| Intl.DisplayNames, 6K region-name lookups | 7.64 ms | 13.70 ms | 1.79x | — |
| String indexOf, 1M searches | 10.21 ms | 17.82 ms | 1.75x | — |
| Numeric `any[]`, 1M iterations | 0.954 ms | 1.66 ms | 1.74x | — |
| Typed-object loop, 500K iterations | 0.381 ms | 0.650 ms | 1.70x | — |
| Write and sum a numeric property on `Object.create(null)`, 100K iterations | 0.610 ms | 1.02 ms | 1.67x | 1.43 ms (`Dictionary<string, object>`) |
| Increment fifth numeric property of a parsed object, 100K times | 0.0699 ms | 0.1166 ms | 1.67x | 1.361 ms (dictionary), 0.261 ms (class) |
| map and sum, 20 passes over 10K integers from 0-9999 | 0.2575 ms | 0.4292 ms | 1.67x | 0.2795 ms (Array.ConvertAll) |
| Parse 20 JSON arrays of 1K records with 16 numeric fields (3 processes) | 7.98 ms | 13.26 ms | 1.66x | 42.09 ms (dictionaries), 11.08 ms (read-only JsonDocument) |
| Numeric class property increments, 2M updates | 1.418 ms | 2.342 ms | 1.65x | 1.415 ms |
| `any` property loop, 350K iterations | 0.266 ms | 0.435 ms | 1.64x | — |
| Update typed fields and sum through a helper, 2M iterations | 1.42 ms | 2.33 ms | 1.64x | 1.39 ms |
| Map 10K number/string values to numbers or undefined and reduce, 20 passes | 1.76 ms | 2.80 ms | 1.59x | — |
| Parse 1,000 three-field records 20 times, without a reviver | 2.77 ms | 4.38 ms | 1.58x | 7.14 ms (records), 10.36 ms (mutable DOM) |
| WritableStream, queue and complete 1K numeric writes | 0.394 ms | 0.618 ms | 1.57x | — |
| reduce and reduceRight, 10 pairs over 10K integers from 0-255 | 0.775 ms | 1.21 ms | 1.56x | — |
| Count numeric values in a mixed array, 500K type checks | 0.285 ms | 0.440 ms | 1.54x | — |
| forEach sum, every and findIndex, 10 passes over 10K integers from 0-255 | 0.577 ms | 0.865 ms | 1.50x | — |
| Typed-object loop, 500K iterations | 0.5 ms | 0.4 ms | 1.49x | — |
| Set.forEach numeric sum, 10 passes over 10K values | 0.4068 ms | 0.5937 ms | 1.46x | 0.0696 ms (HashSet loop) |
| Map.forEach numeric sum, 10 passes over 10K entries | 0.4369 ms | 0.6321 ms | 1.45x | 0.0874 ms (dictionary loop) |
| UTF-8 roundtrip, 1K chunks of 80 UTF-16 code units | 11.23 ms | 16.11 ms | 1.43x | — |
| `==` on mixed values, 1M comparisons | 5.15 ms | 7.26 ms | 1.41x | — |
| join, 20 joins of 10K integers from 0-99 | 1.64 ms | 2.23 ms | 1.36x | — |
| map reading `source[(index + 1) & 8191]` and sum, 10 passes over 10K integers from 0-255 | 0.1726 ms | 0.2317 ms | 1.34x | 0.1743 ms (array loop) |
| Search a map result and sum its 10K integers, 10 passes | 0.0932 ms | 0.1225 ms | 1.31x | 0.1194 ms (`double[]`), 0.1996 ms (`object[]`) |
| Create and read 100K temporary class instances with default parameters | 0.0726 ms | 0.0939 ms | 1.29x | 0.313 ms (classes) |
| Split 10K comma-separated strings, keep three parts, and sum lengths | 1.542 ms | 1.938 ms | 1.26x | 0.382 ms (`string[]`) |
| Sum 100K local arrays of two numbers using index & 1 | 0.0702 ms | 0.0877 ms | 1.25x | — |
| String `.at(index)`, 1M calls | 4.26 ms | 5.28 ms | 1.24x | — |
| toSorted with numeric comparator and traversal, 10 copies of 10K integers | 10.31 ms | 12.78 ms | 1.24x | — |
| Write and sum a numeric field on a function-constructed object, 100K iterations | 0.574 ms | 0.703 ms | 1.23x | 0.0702 ms (class) |
| 100K numeric writes to a two-element mixed array, after reading its numeric element | 0.0282 ms | 0.0344 ms | 1.22x | 0.414 ms (`object[]`) |
| Sum 1K values in a loop, awaiting each value | 0.0430 ms | 0.0491 ms | 1.14x | 0.0248 ms (queued) |
| BigInt add/subtract loop, 100K iterations | 0.440 ms | 0.494 ms | 1.12x | 0.435 ms (`BigInteger`) |
| 100K numeric writes to a four-element mapped array | 0.0378 ms | 0.0419 ms | 1.11x | 0.0377 ms (`double[]`) |
| Sum eight weighted boolean fields on 100K retained class instances | 0.714 ms | 0.778 ms | 1.09x | 0.512 ms (0.584 ms with `double` weights) |
| Reduce 100K number/string/undefined values with a default parameter | 0.596 ms | 0.640 ms | 1.08x | — |
| Mixed numeric strings, 1M conversions | 28.60 ms | 30.37 ms | 1.06x | — |
| Parse, filter, group, sort and serialize 1K records, 10 passes | 3.63 ms | 3.83 ms | 1.06x | 4.07 ms (`JsonSerializer`) |
| Create/read a two-field object in a 100K-iteration loop, with conditional-key deletion elsewhere | 0.0679 ms | 0.0698 ms | 1.03x | 0.0704 ms (struct) |
| Create/read a two-field object in a 100K-iteration loop, with a read-only Reflect alias in the program | 0.0706 ms | 0.0717 ms | 1.02x | — |
| Create/read a two-field object in a 100K-iteration loop, with a constant-key deletion elsewhere in the program | 0.0706 ms | 0.0720 ms | 1.02x | — |
| Create/read a two-field object in a 100K-iteration loop, with a property defined on a function | 0.0711 ms | 0.0725 ms | 1.02x | 0.363 ms (class), 0.0737 ms (struct) |
| Masked integer remainder, 1M iterations | 1.10 ms | 1.11 ms | 1.01x | — |
| Sum 100K local two-number array literals by fixed index | 0.0679 ms | 0.0689 ms | 1.01x | — |
| Float32Array traversal through `any`, 10 passes over 10K elements with a fixed bound | 0.0714 ms | 0.0719 ms | 1.01x | 0.0707 ms (float[]) |
| Literal squares, 2M iterations | 1.40 ms | 1.41 ms | 1.00x | — |
| `any` property loop, 350K iterations | 0.3 ms | 0.3 ms | 1.00x | — |
| Float64Array traversal through `any`, 10 passes over 10K elements with a fixed bound | 0.0727 ms | 0.0730 ms | 1.00x | 0.0724 ms (double[]) |
| Numeric array `.at(-1)`, 1M calls | 3.84 ms | 3.82 ms | 0.99x | — |
| Numeric loop, 20M iterations | 19 ms | 19 ms | 0.99x | — |
| Serialize 10K numbers from 0-255, 20 times | 1.73 ms | 1.71 ms | 0.99x | — |
| Captured numeric callback, 2M calls | 5.24 ms | 5.07 ms | 0.97x | — |
| String ordering, 2M comparisons | 8.98 ms | 8.75 ms | 0.97x | — |
| Map 10K numbers, replace one result with a string, and sum numeric results, 20 passes | 0.637 ms | 0.610 ms | 0.96x | 1.10 ms (LINQ, object[]) |
| Sum mapped numbers and skip strings through a helper, 20 scans of 10,001 values | 0.143 ms | 0.134 ms | 0.94x | 0.143 ms (`object[]`) |
| Float64Array traversal, 10K elements and 100 passes | 0.784 ms | 0.718 ms | 0.92x | — |
| Local class constructor parameters and field read, 100K instances | 0.0687 ms | 0.0633 ms | 0.92x | — |
| Update a class field and read its getter, 100K iterations | 0.0675 ms | 0.0624 ms | 0.92x | — |
| Local class field update and read, 100K instances | 0.0694 ms | 0.0631 ms | 0.91x | — |
| Borrow an object method with call, 100K calls | 0.0719 ms | 0.0651 ms | 0.91x | 0.217 ms (delegate) |
| Borrow an object method with apply and a one-number array, 100K calls | 0.0720 ms | 0.0652 ms | 0.91x | 0.220 ms (delegate) |
| Write and sum a numeric property on an ordinary constructor instance, 100K iterations | 0.0715 ms | 0.0650 ms | 0.91x | 1.83 ms (dictionary), 0.0715 ms (class field) |
| Update a sealed class field and read its getter, 100K iterations | 0.0698 ms | 0.0629 ms | 0.90x | — |
| Assign numbers or undefined and check the type, 1M iterations | 1.02 ms | 0.919 ms | 0.90x | — |
| Call a custom apply handler with an object and a one-number array, 100K calls | 0.0686 ms | 0.0620 ms | 0.90x | 0.2872 ms (`double[]`) |
| Call a custom call handler with an object and a number, 100K calls | 0.0702 ms | 0.0634 ms | 0.90x | 0.0679 ms (delegate) |
| Serialize a 1 MiB ASCII string 10 times | 6.94 ms | 6.19 ms | 0.89x | — |
| Local constructor parameter property and field read, 100K instances | 0.0698 ms | 0.0617 ms | 0.88x | — |
| Class method through a helper, 100K calls | 0.0703 ms | 0.0619 ms | 0.88x | — |
| Object literal method through a helper, 100K calls | 0.0715 ms | 0.0630 ms | 0.88x | 0.0710 ms |
| `Object.keys(value)`, 100K calls and key reads | 1.281 ms | 1.121 ms | 0.88x | 0.942 ms (dictionary) |
| Uint32Array traversal through `any`, 10 passes over 10K elements with a fixed bound | 0.0721 ms | 0.0619 ms | 0.86x | 0.0712 ms (uint[]) |
| `with(5000, 10000)` on a map result, 20 copies of 10K integers from 0-9999 | 0.1739 ms | 0.1490 ms | 0.86x | 0.1050 ms (`object[]`) |
| Response BYOB, read 1 MiB through a reused 16 KiB buffer | 0.957 ms | 0.797 ms | 0.83x | — |
| Construct and traverse 10K class instances with 17 numeric fields | 0.257 ms | 0.213 ms | 0.83x | 0.163 ms (class) |
| Object valueOf, 1M numeric conversions | 27.57 ms | 22.64 ms | 0.82x | — |
| Serialize 1,000 records with 16 numeric fields 20 times, without a replacer | 6.748 ms | 5.471 ms | 0.81x | 11.84 ms (JsonElement) |
| Call a callback with an object and a number, 100K calls | 0.0776 ms | 0.0621 ms | 0.80x | 0.0698 ms (delegate) |
| Array.from of a map result, 20 copies of 10K numbers | 0.2124 ms | 0.1689 ms | 0.80x | 0.1459 ms (boxed array clone) |
| Construct and traverse 100K zero-argument class instances with a field initializer and method | 2.0246 ms | 1.6194 ms | 0.80x | 1.2258 ms (class) |
| Regional number formatting, 10K cached calls across four locales | 9.85 ms | 7.54 ms | 0.77x | — |
| `== null` on nullable arrays, 1M comparisons | 1.51 ms | 1.15 ms | 0.76x | — |
| String substring and first-character read, 1M calls | 14.27 ms | 10.75 ms | 0.75x | — |
| Read varying `keyof` keys through a typed helper from a 64-field object, 100K reads | 1.97 ms | 1.48 ms | 0.75x | — |
| String `charCodeAt(index)`, 1M calls | 2.27 ms | 1.66 ms | 0.73x | — |
| Read varying keys through an `any` helper from a 64-field object, 100K reads | 2.04 ms | 1.49 ms | 0.73x | — |
| `Object.keys` on 3 string fields plus a symbol, 100K calls and a key read | 1.403 ms | 1.026 ms | 0.73x | 6.434 ms (filtered dictionary) |
| Mixed array, 100K elements and 5 traversals | 1.81 ms | 1.314 ms | 0.73x | 1.04 ms (`object[]`) |
| Create, retain, and sum 100K two-number objects | 1.62 ms | 1.15 ms | 0.71x | 1.71 ms (`List<Point>`) |
| Float64Array toSorted and traversal, 10 copies of 10K values | 11.56 ms | 8.06 ms | 0.70x | — |
| Int32Array toSorted and traversal, 10 copies of 10K values | 5.74 ms | 4.03 ms | 0.70x | — |
| TransformStream pipeline, double 1K numbers | 5.17 ms | 3.57 ms | 0.69x | — |
| Run 1K async calls with two awaits each, collect with all, and sum results | 0.228 ms | 0.158 ms | 0.69x | 0.105 ms (queued tasks) |
| Sum five numeric fields from 10K parsed records typed as `any`, 20 passes | 0.510 ms | 0.352 ms | 0.69x | 0.211 ms (classes) |
| ReadableStream, create and drain 1K numbers | 0.281 ms | 0.189 ms | 0.67x | — |
| Parse ten JSON arrays of 10K integers from -5000 to 4999 | 1.3086 ms | 0.8663 ms | 0.66x | 4.2292 ms (`JsonSerializer`) |
| Numeric getter on an Object.create object, 100K reads | 1.95 ms | 1.27 ms | 0.65x | — |
| Construct and traverse 100K class instances whose constructor calls a helper | 2.07 ms | 1.32 ms | 0.64x | 1.18 ms (class) |
| String `codePointAt(index)`, 1M calls | 3.00 ms | 1.90 ms | 0.63x | — |
| Intl.Segmenter, 100 word-segmentation calls and full traversal | 4.14 ms | 2.59 ms | 0.63x | — |
| BigInt64Array toSorted and Number conversion, 10 copies of 10K values | 7.99 ms | 5.00 ms | 0.63x | — |
| Sum 10K numbers, 20 traversals | 0.139 ms | 0.0869 ms | 0.63x | — |
| `toReversed`, 20 copies of 10K integers from 0-9999 | 0.4098 ms | 0.2582 ms | 0.63x | 0.4761 ms (`object[]`) |
| String slice and first-character read, 1M calls | 14.55 ms | 8.98 ms | 0.62x | — |
| Add a 32-digit BigInt literal 10K times | 0.212 ms | 0.132 ms | 0.62x | 0.221 ms (`BigInteger`) |
| Create and traverse 100K retained objects with a numeric field and a method | 3.77 ms | 2.35 ms | 0.62x | 2.10 ms (class/list), 18.29 ms (fresh delegates) |
| Read and sum 200K numeric array elements through a helper | 0.140 ms | 0.0870 ms | 0.62x | 0.141 ms |
| Sum 10K mapped numbers, 20 traversals | 0.142 ms | 0.0864 ms | 0.61x | — |
| Numeric callback, 2M calls (experimental) | 1.38 ms | 0.827 ms | 0.60x | — |
| Traverse 1K array values with for-await-of and sum them | 0.196 ms | 0.118 ms | 0.60x | — |
| Cached date formatter, 1K daily UTC dates in year 10000, Gregorian calendar | 2.10 ms | 1.25 ms | 0.59x | — |
| Call a zero-argument void class method through a helper, 100K calls | 0.0711 ms | 0.0419 ms | 0.59x | 0.0711 ms (double field) |
| Sum 100K values in a loop, awaiting only on the final iteration | 0.717 ms | 0.415 ms | 0.58x | — |
| Read varying string keys through an `any` helper from a Float64Array, 100K reads | 1.23 ms | 0.713 ms | 0.58x | — |
| Create a Map, insert and read 10K entries, then delete half | 1.184 ms | 0.658 ms | 0.56x | 0.395 ms (`Dictionary`) |
| Read `arguments[0]`, 100K reads | 0.176 ms | 0.0949 ms | 0.54x | — |
| Construct and run a chain of 10K handlers | 0.592 ms | 0.308 ms | 0.52x | 0.637 ms (queued Task continuations) |
| ReadableStream tee, drain both branches of 1K numbers | 5.41 ms | 2.69 ms | 0.50x | — |
| Pipe 1K numbers from a ReadableStream to a WritableStream | 2.06 ms | 0.998 ms | 0.48x | — |
| Sum 1K values with an await in try and an increment in finally each iteration | 0.0994 ms | 0.0477 ms | 0.48x | 0.0266 ms (queued) |
| Serialize 1,000 three-field records 20 times, without a replacer | 2.063 ms | 0.988 ms | 0.48x | 2.762 ms (`JsonSerializer`) |
| Sum a numeric field through a method on 100K retained class instances | 0.1944 ms | 0.0927 ms | 0.48x | 0.0716 ms (class loop) |
| Cached emoji collator, 10K comparisons with numeric and punctuation options | 2.43 ms | 1.11 ms | 0.46x | — |
| forEach with source-array reads, 10 passes over 10K integers from 0-255 | 0.538 ms | 0.248 ms | 0.46x | — |
| Object.assign, 1K copies of a three-number record | 0.125 ms | 0.0563 ms | 0.45x | — |
| Create 10K resolved promises, collect with all, and sum results | 1.20 ms | 0.514 ms | 0.43x | 0.196 ms (Task.WhenAll) |
| Uint8Array traversal through `any`, 10 passes over 10K elements with a fixed bound | 0.0721 ms | 0.0312 ms | 0.43x | 0.0719 ms (byte[]) |
| from, 20 copies of 10K packed numbers | 0.427 ms | 0.173 ms | 0.41x | 1.11 ms (boxed values) |
| `toReversed` on a map result, 20 copies of 10K integers from 0-9999 | 0.6054 ms | 0.2493 ms | 0.41x | 0.4299 ms (`object[]`) |
| Attach 10K handlers to one pending promise and sum their results | 1.9108 ms | 0.7839 ms | 0.41x | 0.9745 ms (queued Task continuations) |
| Numeric string index and comparison, 1M reads | 4.86 ms | 1.93 ms | 0.40x | — |
| Class getter returning `this.base * 2 + 1`, 100K reads | 0.0682 ms | 0.0274 ms | 0.40x | — |
| Class numeric getter, 100K reads | 0.0702 ms | 0.0274 ms | 0.39x | — |
| Read and sum one numeric element 100K times through a mixed-array helper | 0.0698 ms | 0.0273 ms | 0.39x | 0.0675 ms (`object[]`) |
| Call `slice(5)` by name on an `any` six-character string, 100K calls | 0.0702 ms | 0.0276 ms | 0.39x | 0.389 ms (`Substring`), 0.0698 ms (span length) |
| ReadableStream BYOB, read 1K one-byte chunks into a reused buffer | 4.46 ms | 1.71 ms | 0.38x | — |
| Response text from 1K four-byte stream chunks | 0.916 ms | 0.343 ms | 0.37x | — |
| Regional number formatting, 1K new formatters with one call each | 90.24 ms | 31.25 ms | 0.35x | — |
| Currency names, 10K cached calls across German, French, Russian and British English | 28.24 ms | 9.55 ms | 0.34x | — |
| Reduce 10K number/string values to a numeric sum, 20 passes | 0.526 ms | 0.179 ms | 0.34x | 0.184 ms (`Aggregate`) |
| Cached compact number formatters, 10K calls across four locales | 39.01 ms | 13.04 ms | 0.33x | — |
| Map 10K number/string values to numbers and sum, 20 passes | 1.69 ms | 0.540 ms | 0.32x | — |
| Count string values in a mixed array, 500K type checks | 1.38 ms | 0.429 ms | 0.31x | — |
| Object spread, 100K copies stored in an array | 5.51 ms | 1.66 ms | 0.30x | — |
| Add an `any` value to a number, 200K additions | 0.185 ms | 0.0548 ms | 0.30x | — |
| Call 100K callbacks stored in an array | 0.420 ms | 0.126 ms | 0.30x | 0.245 ms (delegates) |
| Serialize 10K numbers divided by 7, 20 times | 23.89 ms | 6.95 ms | 0.29x | 23.22 ms (JsonSerializer) |
| Self-returning function, 2M calls | 1.97 ms | 0.572 ms | 0.29x | 1.51 ms (delegate) |
| Cached date formatter, 1K daily UTC dates in 2024, Chinese calendar | 83.9 ms | 23.8 ms | 0.28x | — |
| Construct objects with a numeric argument and sum their field, 100K instances | 7.84 ms | 2.16 ms | 0.28x | 0.278 ms (class) |
| Retained class instances with number, string and boolean fields, 100K instances; one server GC heap for both .NET builds | 4.08 ms | 1.125 ms | 0.28x | 1.100 ms |
| `Object.keys` on 16 fields added in a loop, 100K calls and a key read | 6.452 ms | 1.836 ms | 0.28x | 4.585 ms (dictionary) |
| Retained numeric class instances and field traversal, 100K instances | 4.50 ms | 1.165 ms | 0.26x | 1.012 ms |
| Create and call 100K callbacks stored in an array | 5.33 ms | 1.37 ms | 0.26x | 6.47 ms (fresh delegates) |
| Sum 1K values from a generator | 0.0461 ms | 0.0115 ms | 0.25x | — |
| Retained class instances with number, string and boolean fields, 100K instances | 6.26 ms | 1.551 ms | 0.25x | 1.832 ms |
| Long meter units, 10K cached calls across German, French, Russian and British English | 51.31 ms | 8.94 ms | 0.17x | — |
| Local year/hour reads, 1K daily timestamp changes on one Date, starting in 2020 | 0.759 ms | 0.0319 ms | 0.04x | — |
| Local year/hour reads, 1K daily timestamp changes on one Date, starting in 20000 | 1.34 ms | 0.0317 ms | 0.02x | — |

</details>

Compilation times (including compiler startup):

| Source | tsnetc | Precompiled tsnetc | tsc (`--skipDefaultLibCheck`) |
|---|---|---|---|
| Small numeric benchmark | 309.24 ms | 242.21 ms | 99.92 ms |
| 5,000 variables | 602.62 ms | 415.32 ms | 139.36 ms |
| 500 functions with object parameters | 609.18 ms | 484.97 ms | 152.28 ms |

Measured on Ryzen 9 3900X, Windows x64, Node 25.9.0, .NET 10, TypeScript 7.0.2
