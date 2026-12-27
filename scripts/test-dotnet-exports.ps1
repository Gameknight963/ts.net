param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    if (!$SkipBuild) {
        foreach ($project in 'compiler', 'runtime') {
            dotnet build $project -c Release -v:q -m:1 -p:UseSharedCompilation=false
            if ($LASTEXITCODE) { throw "Failed to build $project" }
        }
    }

    $compiler = 'compiler/bin/Release/net10.0/tsnetc.dll'
    $source = 'tests/dotnet-exports'
    $root = Join-Path $PWD 'artifacts/dotnet-exports'
    $runtime = 'compiler/bin/Release/net10.0/tsnetc.runtimeconfig.json'
    tsc.cmd -p $source
    if ($LASTEXITCODE) { throw 'TypeScript declarations failed to check' }

    # Node has no CLR int type. Spell out its 32-bit arithmetic for comparison.
    $expected = (& node -e 'const max = 2147483647; for (const n of [(max+1)|0, max+1, Math.imul(max,max), Math.trunc(-17/5), -17%5, max+0.5, `hello`, false]) console.log(n)') -join "`n"
    if ($LASTEXITCODE) { throw 'Node reference failed' }

    foreach ($mode in 'default', 'typed', 'debug') {
        $output = Join-Path $root $mode
        [IO.Directory]::CreateDirectory($output) | Out-Null
        $options = @()
        if ($mode -eq 'typed') { $options += '--no-dynamic' }
        if ($mode -eq 'debug') { $options += '--debug', '--no-optimize' }
        dotnet $compiler @options -p $source --emit-mlir "$output/Lib.mlir" "$source/main.ts" "$output/Lib.dll"
        if ($LASTEXITCODE) { throw "Compilation failed: $mode" }
        dotnet $compiler @options --allow-unsafe --emit-mlir "$output/Pointers.mlir" "$source/pointers.ts" "$output/Pointers.dll"
        if ($LASTEXITCODE) { throw "Pointer export compilation failed in $mode" }
        Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $output -Force
        $actual = (& dotnet exec --runtimeconfig $runtime "$output/Lib.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "Unexpected $mode output: $actual" }
    }
    if ((Get-FileHash "$root/default/Lib.mlir").Hash -ne (Get-FileHash "$root/typed/Lib.mlir").Hash) {
        throw 'Default and --no-dynamic output differ'
    }

    Set-Content "$root/only.ts" '/** @dotnet */ export enum Status { First = -2147483648, Second }'
    dotnet $compiler --no-dynamic "$root/only.ts" "$root/Only.dll"
    if ($LASTEXITCODE) { throw 'Enum-only compilation failed' }
    dotnet $compiler --emit-reference-types "$root/only.d.ts" "$root/Only.dll"
    if ($LASTEXITCODE -or (Get-Content "$root/only.d.ts" -Raw) -notmatch '(?s)dotnet:Only.*enum Status.*Second = -2147483647') {
        throw 'Enum-only declarations missing or incorrect'
    }

    Set-Content "$root/units.ts" '/** @dotnet */ export const Hours = 24 as const, Minutes = 60;'
    dotnet $compiler --no-dynamic "$root/units.ts" "$root/Units.dll"
    if ($LASTEXITCODE) { throw 'Constant-only library compilation failed' }
    Set-Content "$root/use-units.ts" 'import { Hours, Minutes } from "dotnet:Units.Units"; console.log(Hours * Minutes);'
    dotnet $compiler --no-dynamic -r "$root/Units.dll" "$root/use-units.ts" "$root/default/Clock.dll"
    if ($LASTEXITCODE) { throw 'Constant-only consumer compilation failed' }
    $actual = & dotnet exec --runtimeconfig $runtime "$root/default/Clock.dll"
    if ($LASTEXITCODE -or $actual -cne '1440') { throw "Incorrect imported constants: $actual" }

    # Compile the C# client once and swap the referenced assembly without recompiling.
    dotnet build $source -c Release -v:q -m:1 -p:UseSharedCompilation=false "-p:LibraryDirectory=$root/default"
    if ($LASTEXITCODE) { throw 'C# consumer build failed' }
    $client = "$source/bin/Release/net10.0"
    $packs = dotnet msbuild "$source/Consumer.csproj" -nologo -t:ProcessFrameworkReferences -getItem:TargetingPack | Out-String | ConvertFrom-Json
    if ($LASTEXITCODE) { throw 'Failed to locate the .NET reference assemblies' }
    $pack = $packs.Items.TargetingPack | Where-Object Identity -eq 'Microsoft.NETCore.App'
    $framework = "$($pack.Path)/ref/$($pack.TargetFramework)"
    & "$PSScriptRoot/test-dotnet-forwarding.ps1" -Framework $framework
    & "$PSScriptRoot/test-dotnet-binary.ps1" -Framework $framework
    & "$PSScriptRoot/test-dotnet-tuples.ps1" -Framework $framework
    # Checking all assemblies together catches inheritance conflicts that are
    # invisible when a base type or interface is in a different assembly.
    $frameworkReferences = foreach ($file in Get-ChildItem $framework -Filter '*.dll') {
        '-r'
        $file.FullName
    }
    dotnet $compiler @frameworkReferences --emit-reference-types "$root/framework.d.ts"
    if ($LASTEXITCODE) { throw 'Could not import the .NET reference pack' }
    tsc.cmd --noEmit --strict --target es2022 --module commonjs frontend/dotnet.d.ts "$root/framework.d.ts" "$source/framework.ts"
    if ($LASTEXITCODE) { throw 'Invalid declarations in the .NET reference pack' }
    foreach ($mode in 'default', 'typed', 'debug') {
        Copy-Item "$root/$mode/Lib.dll" $client -Force
        Copy-Item "$root/$mode/Pointers.dll" $client -Force
        $managed = (& dotnet "$client/Consumer.dll") -join "`n"
        if ($LASTEXITCODE -or $managed -cne "$expected`nPASS C# calls to TypeScript") { throw "C# call failed in ${mode}: $managed" }

        $output = "$root/$mode"
        Copy-Item "$client/Consumer.dll" $output -Force
        $options = @()
        if ($mode -eq 'typed') { $options += '--no-dynamic' }
        if ($mode -eq 'debug') { $options += '--debug', '--no-optimize' }
        dotnet $compiler @options --reference "$output/Lib.dll" -r "$output/Consumer.dll" --emit-mlir "$output/Imports.mlir" "$source/imports.ts" "$output/Imports.dll"
        if ($LASTEXITCODE) { throw "Import compilation failed: $mode" }
        $actual = (& dotnet exec --runtimeconfig $runtime "$output/Imports.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne "$expected`n42`n27`n1.5`n-2147483648`nright`ntrue`ntext one`ninteger 42`ntext three`ninteger 8`n-5`n7`n16 -2 -1 true`n42 hello 65 -1 true 3.125`ntrue`n4 10 14`n14 test true`n27 28 ok`ntest true`n8 8 16`n19 19 7`nwest 7 9 10`nbefore after 12`n10 5`n6 5 4 test 3 27`n8 12 14 8 6`n6 6 1`nb 2 13`n10 1 26 3`n8`n8 12 12`n47 48 49 2`ntrue formatted=9`nformatted=12`ndefault`n12 10 entry4 b! updated5`n42 2.5 true 8`n3 4 7 4 5 5 5 12`nmissing false true`ntrue true true true") {
            throw "Incorrect imported calls in ${mode}: $actual"
        }
        dotnet $compiler @options -r "$output/Lib.dll" -r "$output/Consumer.dll" --emit-mlir "$output/WideUse.mlir" "$source/wide-imports.ts" "$output/WideUse.dll"
        if ($LASTEXITCODE) { throw "64-bit imports failed in $mode" }
        $actual = (& dotnet exec --runtimeconfig $runtime "$output/WideUse.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne "$expected`ntrue true`ntrue true`ntrue true false`ntrue true`ntrue`ntrue true`ntrue true true`n1 2 true`ntrue true true`ntrue true true`ntrue true") {
            throw "Incorrect 64-bit result in ${mode}: $actual"
        }
        dotnet $compiler @options --allow-unsafe -r "$output/Pointers.dll" -r "$output/Consumer.dll" --emit-mlir "$output/PointerImports.mlir" "$source/pointer-imports.ts" "$output/PointerImports.dll"
        if ($LASTEXITCODE) { throw "Pointer imports failed in $mode" }
        $actual = (& dotnet exec --runtimeconfig $runtime "$output/PointerImports.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne "2 1 22 0`n37 37`n24 24`ntrue true`n43 8`n9 8 9 9`n4`n7 3 3 9`nchanged text 42`n9 21`n7 17`n9 12 10`n12 7 7 1407") { throw "Incorrect pointer access in ${mode}: $actual" }
        $managed = (& dotnet "$client/Consumer.dll" samples "$output/PointerImports.dll") -join "`n"
        if ($LASTEXITCODE -or $managed -cne $actual) { throw "Incorrect struct pointer exports in ${mode}: $managed" }
        dotnet $compiler @options -r "$output/Lib.dll" -r "$output/Consumer.dll" --emit-mlir "$output/Overloads.mlir" "$source/overloads.ts" "$output/Overloads.dll"
        if ($LASTEXITCODE) { throw "Numeric overload compilation failed in $mode" }
        $actual = (& dotnet exec --runtimeconfig $runtime "$output/Overloads.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne "$expected`n11 21 21 11`n21 41`n11 21`n1 2`n1 2`nint double`n1 0 0 1`n3 7`n19 6`nai3 bd2 cd1`ninteger true base true`ninteger integer true`nupdated true true`ntrue true 42 generic 2 1`n3 4") {
            throw "Unexpected numeric overloads in ${mode}: $actual"
        }
        foreach ($name in 'state', 'state-cycle') {
            dotnet $compiler @options -r "$output/Consumer.dll" --emit-mlir "$output/$name.mlir" "$source/$name.ts" "$output/$name.dll"
            if ($LASTEXITCODE) { throw "Module compilation failed for $name in $mode" }
        }
        dotnet "$client/Consumer.dll" "$output/state.dll" "$output/state-cycle.dll"
        if ($LASTEXITCODE) { throw "Module initialization failed in $mode" }
        try {
            $ErrorActionPreference = 'Continue'
            $early = (& dotnet exec --runtimeconfig $runtime "$output/state-cycle.dll" 2>&1) -join "`n"
        } finally {
            $ErrorActionPreference = 'Stop'
        }
        if ($LASTEXITCODE -ne 1 -or $early -notmatch 'before initialization') { throw "Invalid cycle result in ${mode}: $early" }
        dotnet $compiler @options -r "$output/Consumer.dll" -r "$output/Lib.dll" --emit-mlir "$output/ManagedRefs.mlir" "$source/reference-imports.ts" "$output/ManagedRefs.dll"
        if ($LASTEXITCODE) { throw "Managed reference compilation failed in $mode" }
        $actual = (& dotnet exec --runtimeconfig $runtime "$output/ManagedRefs.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne "$expected`n3 55 19 43`n10 10`n11 11 12`n24 24`n24 48`n96 48`n2.5 true ok!`n1 true true`n4294967295 3 4`n5 false ok!!`n123 123`n18 18") {
            throw "Incorrect managed references in ${mode}: $actual"
        }
        dotnet $compiler @options -r "$output/Consumer.dll" -r "$output/Lib.dll" --emit-mlir "$output/Vectors.mlir" "$source/vector-imports.ts" "$output/Vectors.dll"
        if ($LASTEXITCODE) { throw "Vector compilation failed in $mode" }
        $actual = (& dotnet exec --runtimeconfig $runtime "$output/Vectors.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne "$expected`n16777216 0 16777216 16777216 0.5`n16777216 16777216 16777216 16777216`nfloat double 1.25 33554432`n-Infinity`n16777216 16777216 16777216`n3 4294967295 4294967295 2147483647`ntrue 0 -4294967295 4294967294 4294967294 2147483647`nunsigned signed 2147483648 2147483648`n4294967295 0 4294967295`n65535 55296 57343 char ushort 55296`n55297 55297 65535`n255 -128 0 0 127 -32768 65535`n0 256 8 32 64`n24`nint double true`n1 5 3 3.75 true one!`n5 6 2`n2 20 21 21`n20 10 30`n9 6`n12992`nx/y 1 3`n11 32 10 9`n42 6 true`n6 42 0 3 3`n6 42 1`n12 2 ok 6 18 18 7`n6 2 1 15995`na/b 1 1 0`n4 12`n5 4") {
            throw "Incorrect .NET vectors in ${mode}: $actual"
        }
        dotnet $compiler @options -r "$output/Consumer.dll" "$source/uncaught.ts" "$output/Uncaught.dll"
        if ($LASTEXITCODE) { throw "Uncaught exception compilation failed in $mode" }
        try {
            $ErrorActionPreference = 'Continue'
            $diagnostic = (& dotnet exec --runtimeconfig $runtime "$output/Uncaught.dll" 2>&1) -join "`n"
        } finally {
            $ErrorActionPreference = 'Stop'
        }
        if ($LASTEXITCODE -ne 1 -or $diagnostic -notmatch 'Example.Failure: unhandled in entry' -or
            $mode -eq 'debug' -and $diagnostic -notmatch 'uncaught\.ts:line 2') {
            throw "Incorrect uncaught exception in ${mode}: $diagnostic"
        }
        dotnet $compiler @options -r "$output/Consumer.dll" -r "$framework/System.Runtime.dll" --emit-mlir "$output/RefVectors.mlir" "$source/reference-vectors.ts" "$output/RefVectors.dll"
        if ($LASTEXITCODE) { throw "Reference vector compilation failed in $mode" }
        $actual = & dotnet "$client/Consumer.dll" vectors "$output/RefVectors.dll"
        if ($LASTEXITCODE -or ($actual -join '|') -cne '6 1 5|12 12 42 1 3 3') { throw "Reference vector check failed in ${mode}: $actual" }
        if ($mode -eq 'typed') {
            $previousTiering = $env:DOTNET_TieredCompilation
            try {
                $env:DOTNET_TieredCompilation = '0'
                $optimized = & dotnet "$client/Consumer.dll" vectors "$output/RefVectors.dll"
                if ($LASTEXITCODE -or ($optimized -join '|') -cne ($actual -join '|')) { throw "Optimized array checks failed: $optimized" }
            } finally { $env:DOTNET_TieredCompilation = $previousTiering }
        }
        dotnet $compiler @options -r "$output/Consumer.dll" -r "$output/RefVectors.dll" -r "$framework/System.Runtime.dll" --emit-mlir "$output/SpanImports.mlir" "$source/span-imports.ts" "$output/SpanImports.dll"
        if ($LASTEXITCODE) { throw "Span import compilation failed in $mode" }
        $actual = (& dotnet exec --runtimeconfig $runtime "$output/SpanImports.dll") -join '|'
        if ($LASTEXITCODE -or $actual -cne '6 1 5|12 12 42 1 3 3|3 8 12|0 0|2 55') { throw "Incorrect imported spans in ${mode}: $actual" }
        dotnet $compiler @options -r "$output/Consumer.dll" -r "$output/RefVectors.dll" --emit-mlir "$output/GenericUse.mlir" "$source/generic-imports.ts" "$output/GenericUse.dll"
        if ($LASTEXITCODE) { throw "Generic imports failed in $mode" }
        $actual = (& dotnet exec --runtimeconfig $runtime "$output/GenericUse.dll") -join '|'
        if ($LASTEXITCODE -or $actual -cne 'book! book! >book! book!|next 8 8|1 1 1 9|6 1 5|12 12 42 1 3 3|20 19 ok ok next!|ok 19 1|42 true|10 11|nested nested 25|alpha 17|25 77|paired left 5 5|6 5 updated 1.25 9 two|-3|21|17 17 15 16|21|15|139 8 108 15|10 7 12 data 18|fivenext auto child|5 7 9 0 1|pair 6 2 8|intdouble int double|6 3 121 107 1 2|4 17 19|true 22 value=7|16 24|1 12 formatted=16 21 7|9 4 label=5 16 255|42 40 22') {
            throw "Incorrect generic calls in ${mode}: $actual"
        }
        dotnet $compiler @options -r "$output/Consumer.dll" --emit-mlir "$output/Callers.mlir" "$source/callers.ts" "$output/Callers.dll"
        if ($LASTEXITCODE) { throw "Caller information compilation failed in $mode" }
        $actual = (& dotnet exec --runtimeconfig $runtime "$output/Callers.dll") -join ';'
        $callerOutput = '7|value + 2|inspect|callers.ts|6;1|default|<Main>$|callers.ts|10;8|custom|member|other.ts|99;("hi" + "there");13 123'
        if ($LASTEXITCODE -or $actual -cne "$callerOutput;missing|-1 one|-1 two|2;true false") {
            throw "Incorrect .NET caller information in ${mode}: $actual"
        }
        dotnet $compiler @options -r "$output/Consumer.dll" --emit-mlir "$output/Extensions.mlir" "$source/extensions.ts" "$output/Extensions.dll"
        if ($LASTEXITCODE) { throw "Extension compilation failed in $mode" }
        $actual = (& dotnet exec --runtimeconfig $runtime "$output/Extensions.dll") -join '|'
        if ($LASTEXITCODE -or $actual -cne '4 8 10|ok [test] 6|10 yes|3 4 5 extension 7|value=7 4 42 names:one|left right|3 base|8 8') { throw "Extension check failed in ${mode}: $actual" }
        dotnet $compiler @options -r "$output/Consumer.dll" --emit-mlir "$output/Initializers.mlir" "$source/initializers.ts" "$output/Initializers.dll"
        if ($LASTEXITCODE) { throw "Initializer compilation failed in $mode" }
        $actual = (& dotnet exec --runtimeconfig $runtime "$output/Initializers.dll") -join '|'
        if ($LASTEXITCODE -or $actual -cne 'five 8 5 9 1234|9 default 7 6|2 10') { throw "Initializer check failed in ${mode}: $actual" }
        dotnet $compiler @options -r "$output/Consumer.dll" --emit-mlir "$output/Volatile.mlir" "$source/volatile.ts" "$output/Volatile.dll"
        if ($LASTEXITCODE) { throw "Volatile field compilation failed in $mode" }
        $actual = & dotnet "$client/Consumer.dll" volatile "$output/Volatile.dll"
        if ($LASTEXITCODE -or $actual -cne '41 43') { throw "Volatile field check failed in ${mode}: $actual" }
        dotnet $compiler @options -r "$output/Consumer.dll" --emit-mlir "$output/Instances.mlir" "$source/instances.ts" "$output/Instances.dll"
        if ($LASTEXITCODE) { throw "Instance compilation failed: $mode" }
        $managedInstances = (& dotnet "$client/Consumer.dll" "$output/Instances.dll") -join "`n"
        if ($LASTEXITCODE) { throw "C# call to void export failed: $mode" }
        $actual = (& dotnet exec --runtimeconfig $runtime "$output/Instances.dll") -join "`n"
        $expectedInstances = @('9','true','20','3','8','3','false','0','14','14','10','15','16','23','23','3',
            '12','12','13','20','-2147483648','true','true','1.25','true none true','-8','10.5','14','-14','hello!','10','14',
            '4','1','1','5','10','6','14','12','zero','true','3','-1','2',
            'a/b/c','123','4','true','2.5','one','many','string','number',
            '255','0','255','0','-1','-128','255','255','0','32767','0','-32768','255',
            'early write','true','false','true true 1','true','false 31','true','false 1','true','true 12','12','true 16 12') -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expectedInstances -or $managedInstances -cne $expectedInstances) {
            throw "Incorrect instance calls in ${mode}: $actual"
        }
        dotnet $compiler @options -r "$output/Consumer.dll" --emit-mlir "$output/Inheritance.mlir" "$source/inheritance.ts" "$output/Inheritance.dll"
        if ($LASTEXITCODE) { throw "Inheritance compilation failed: $mode" }
        $actual = (& dotnet exec --runtimeconfig $runtime "$output/Inheritance.dll") -join "`n"
        $expectedInheritance = @('45','9','16','1','11','-1','21','42','20','23','24','25','26',
            'true','2','true','36','9','true','true','18','9','16','true','17','seventeen','read','12','aa','42') -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expectedInheritance) { throw "Incorrect inherited calls in ${mode}: $actual" }
        dotnet $compiler @options -r "$output/Consumer.dll" --emit-mlir "$output/Objects.mlir" "$source/object-imports.ts" "$output/Objects.dll"
        if ($LASTEXITCODE) { throw "Object import compilation failed in $mode" }
        $actual = (& dotnet exec --runtimeconfig $runtime "$output/Objects.dll") -join '|'
        if ($LASTEXITCODE -or $actual -cne 'true true true|true true false object none|true true false true true|true  false|true 0 0|true true 12 1|true true true|true value fallback|true missing true|true|true true true|true first true true|true changed|true false Int32 42 hello') { throw "Incorrect object conversions in ${mode}: $actual" }

        dotnet $compiler @options @frameworkReferences --emit-mlir "$output/Framework.mlir" "$source/framework.ts" "$output/Framework.dll"
        if ($LASTEXITCODE) { throw "Framework compilation failed: $mode" }
        $actual = (& dotnet exec --runtimeconfig $runtime "$output/Framework.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne "42 true true true`n7 16 3`nfalse 27 true 0 0`n2 5 9 true`n0 b`ntrue 7 false 0`none/three`n0`ntrue`none`ntrue`ntrue`nfalse`ntrue 42 42`nfalse 0`ntrue 4294967295 0 0`n0 10`ntrue true`ntrue true`n-9007199254740993`n18446744073709551615`ntrue true`n3 true 1`nbad argument`ntrue false false true") { throw "Unexpected framework calls in ${mode}: $actual" }
        $managed = (& dotnet "$client/Consumer.dll" scalars "$output/Framework.dll") -join "`n"
        if ($LASTEXITCODE -or $managed -cne $actual) { throw "C# calls to framework exports failed in ${mode}: $managed" }
    }
    foreach ($name in 'state', 'state-cycle', 'Overloads', 'Volatile', 'Initializers', 'Extensions', 'Callers', 'Vectors', 'ManagedRefs', 'RefVectors', 'SpanImports', 'Pointers', 'PointerImports', 'WideUse', 'GenericUse', 'Objects') {
        if ((Get-FileHash "$root/default/$name.mlir").Hash -ne (Get-FileHash "$root/typed/$name.mlir").Hash) {
            throw "Default and --no-dynamic module initialization differ for $name"
        }
    }
    if ((Get-FileHash "$root/default/Framework.mlir").Hash -ne (Get-FileHash "$root/typed/Framework.mlir").Hash) {
        throw 'Default and --no-dynamic framework output differ'
    }
    if ((Get-FileHash "$root/default/Inheritance.mlir").Hash -ne (Get-FileHash "$root/typed/Inheritance.mlir").Hash) {
        throw 'Default and --no-dynamic inheritance output differ'
    }
    if ((Get-FileHash "$root/default/Instances.mlir").Hash -ne (Get-FileHash "$root/typed/Instances.mlir").Hash) {
        throw 'Default and --no-dynamic instance output differ'
    }
    if ((Get-FileHash "$root/default/Imports.mlir").Hash -ne (Get-FileHash "$root/typed/Imports.mlir").Hash) {
        throw 'Default and --no-dynamic import output differ'
    }

    $editor = "$root/refs.d.ts"
    dotnet $compiler --emit-reference-types "$root/overloads.d.ts" -r "$client/Consumer.dll" -r "$client/Lib.dll"
    if ($LASTEXITCODE) { throw 'Failed to emit overloaded declarations' }
    tsc.cmd --noEmit --strict --target es2022 --module commonjs frontend/dotnet.d.ts "$root/overloads.d.ts" "$source/imports.ts" "$source/overloads.ts" "$source/extensions.ts" "$source/initializers.ts" "$source/vector-imports.ts"
    if ($LASTEXITCODE) { throw 'The editor and compiler disagree on numeric overload results' }
    Set-Content "$root/editor.ts" 'const value: number = 42;'
    dotnet $compiler --emit-reference-types $editor -r "$client/Consumer.dll" "$root/editor.ts" "$root/Editor.dll"
    if ($LASTEXITCODE) { throw 'Failed to emit reference declarations' }
    dotnet $compiler --emit-reference-types "$root/standalone.d.ts" -r "$client/Consumer.dll"
    if ($LASTEXITCODE -or (Get-FileHash $editor).Hash -ne (Get-FileHash "$root/standalone.d.ts").Hash) {
        throw 'Standalone and compile-time declaration output differ'
    }
    $declarations = Get-Content $editor -Raw
    if ($declarations -notmatch 'Format\(prefix: string, suffix: string\)' -or
        $declarations -notmatch 'Score\(start: .*?, \.\.\.values:' -or
        $declarations -notmatch 'Rename\(_default: .*?, arg1:') {
        throw 'Missing .NET parameter names or duplicate reserved names'
    }
    tsc.cmd --strict --target es2022 --module commonjs --noEmit frontend/dotnet.d.ts $editor "$source/inheritance.ts"
    if ($LASTEXITCODE) { throw 'Generated declarations failed to typecheck' }
    dotnet $compiler --emit-reference-types $editor "$root/editor.ts" "$root/Editor.dll"
    if ($LASTEXITCODE -or (Select-String -Path $editor -SimpleMatch 'dotnet:Example')) { throw 'Stale reference declarations' }
    $handwritten = 'declare const userValue: number;'
    Set-Content "$root/handwritten.d.ts" $handwritten
    try {
        $ErrorActionPreference = 'Continue'
        $diagnostic = (& dotnet $compiler --emit-reference-types "$root/handwritten.d.ts" "$root/editor.ts" "$root/Editor.dll" 2>&1) -join "`n"
    } finally {
        $ErrorActionPreference = 'Stop'
    }
    if (!$LASTEXITCODE -or $diagnostic -notmatch 'Refusing to overwrite' -or (Get-Content "$root/handwritten.d.ts") -cne $handwritten) {
        throw 'Handwritten declaration protection failed'
    }

    Set-Content "$root/invalid.ts" @'
import type { Ptr } from "dotnet";
/** @dotnet */ export function bad(p: Ptr<string>): string { return p.value; }
'@
    try {
        $ErrorActionPreference = 'Continue'
        $diagnostic = (& dotnet $compiler --allow-unsafe "$root/invalid.ts" "$root/Invalid.dll" 2>&1) -join "`n"
    } finally {
        $ErrorActionPreference = 'Stop'
    }
    if (!$LASTEXITCODE -or $diagnostic -notmatch 'unmanaged element') { throw "Unexpected managed pointer result: $diagnostic" }

    Set-Content "$root/invalid.ts" @'
import type { Ptr } from "dotnet";
import type { ManagedSample } from "dotnet:Example";
/** @dotnet */ export function bad(p: Ptr<ManagedSample>): ManagedSample { return p.value; }
'@
    try {
        $ErrorActionPreference = 'Continue'
        $diagnostic = (& dotnet $compiler --allow-unsafe -r "$client/Consumer.dll" "$root/invalid.ts" "$root/Invalid.dll" 2>&1) -join "`n"
    } finally {
        $ErrorActionPreference = 'Stop'
    }
    if (!$LASTEXITCODE -or $diagnostic -notmatch 'unmanaged element') { throw "Unexpected struct pointer result: $diagnostic" }

    Set-Content "$root/invalid.ts" @'
import type { int, Ptr } from "dotnet";
/** @dotnet struct */ export class Box { constructor(public field: Child) {} Read(p: Ptr<Box>):Box {return p.value;} }
/** @dotnet struct */ export class Child { constructor(public text:string) {} }
'@
    try {
        $ErrorActionPreference = 'Continue'
        $diagnostic = (& dotnet $compiler --allow-unsafe "$root/invalid.ts" "$root/Invalid.dll" 2>&1) -join "`n"
    } finally { $ErrorActionPreference = 'Stop' }
    if (!$LASTEXITCODE -or $diagnostic -notmatch 'unmanaged element') { throw "Unexpected nested struct pointer result: $diagnostic" }

    foreach ($element in 'Reordered<string, int>', 'HiddenReference<int>', 'CellPair<string>') {
        Set-Content "$root/invalid.ts" @"
import type { int, Ptr } from "dotnet";
import type { HiddenReference, Reordered } from "dotnet:Example";
import type { CellPair } from "dotnet:Config";
/** @dotnet */ export function bad(p: Ptr<$element>): void {}
"@
        try {
            $ErrorActionPreference = 'Continue'
            $diagnostic = (& dotnet $compiler --allow-unsafe --no-dynamic -r "$client/Consumer.dll" -r "$client/Pointers.dll" "$root/invalid.ts" "$root/Invalid.dll" 2>&1) -join "`n"
        } finally { $ErrorActionPreference = 'Stop' }
        if (!$LASTEXITCODE -or $diagnostic -notmatch 'unmanaged element') { throw "Unexpected $element pointer result: $diagnostic" }
    }

    Set-Content "$root/invalid.ts" @'
import type { int } from "dotnet";
import type { Span } from "dotnet:System";
import { LocalBuffer } from "dotnet:Example";
/** @dotnet Config.Windows */
export function bad(): Span<int> { const buffer: LocalBuffer = new LocalBuffer(); return buffer.View().Slice(0); }
'@
    try {
        $ErrorActionPreference = 'Continue'
        $diagnostic = (& dotnet $compiler --no-dynamic -r "$client/Consumer.dll" -r "$framework/System.Runtime.dll" "$root/invalid.ts" "$root/Invalid.dll" 2>&1) -join "`n"
    } finally { $ErrorActionPreference = 'Stop' }
    if (!$LASTEXITCODE -or $diagnostic -notmatch 'temporary struct receiver') { throw "Unexpected span escape result: $diagnostic" }

    Set-Content "$root/invalid.ts" @'
import type { Ref, int } from "dotnet";
import type { Window } from "dotnet:Example";
/** @dotnet Config.Windows */
export function leak(input: Window): Window {
    const temporary: Ref<int> = { value: 1 };
    input.Reset(temporary);
    return input;
}
'@
    try {
        $ErrorActionPreference = 'Continue'
        $diagnostic = (& dotnet $compiler --no-dynamic -r "$client/Consumer.dll" -r "$framework/System.Runtime.dll" "$root/invalid.ts" "$root/Invalid.dll" 2>&1) -join "`n"
    } finally { $ErrorActionPreference = 'Stop' }
    if (!$LASTEXITCODE -or $diagnostic -notmatch 'local or out parameter') { throw "Unexpected ref struct escape result: $diagnostic" }

    Set-Content "$root/decorators.ts" @'
import { attribute as metadata, target } from "dotnet";
import { STAThreadAttribute } from "dotnet:System";
metadata(target.entryPoint, STAThreadAttribute());
function attribute(value: string): void { console.log(value); }
function ObsoleteAttribute(): (value: unknown) => void {
    return (value: unknown): void => { attribute("decorated"); };
}
@ObsoleteAttribute()
class Ordinary {}
attribute("called");
'@
    dotnet $compiler -r "$framework/System.Runtime.dll" "$root/decorators.ts" "$root/default/Decorators.dll"
    if ($LASTEXITCODE) { throw 'CLR and runtime decorators should compile together' }
    $result = (& dotnet exec --runtimeconfig $runtime "$root/default/Decorators.dll") -join '|'
    if ($LASTEXITCODE -or $result -cne 'decorated|called') { throw "Ordinary decorators or calls were erased: $result" }

    $invalidFramework = @{
        'import { ValueTask } from "dotnet:System.Threading.Tasks";
/** @dotnet */
export async function bad(value: ValueTask): Promise<void> { value.then((): void => {}); }' = 'Use await on a CLR task'
        'import { Exception } from "dotnet:System";
/** @dotnet */
export async function bad(value: Exception): Promise<void> { await using lease = value; }' = 'TS2851'
        'import type { Ref, int } from "dotnet";
/** @dotnet */
export async function bad(value: Ref<int>): Promise<int> { return value.value; }' = 'reference or pointer parameters'
        'import { Task } from "dotnet:System.Threading.Tasks";
/** @dotnet */
export async function bad(value: Task): Promise<void> { value.then((): void => {}); }' = 'Use await on a CLR task'
        'import type { int } from "dotnet";
/** @dotnet */
export async function bad(): Promise<int> { return await Promise.resolve(42); }' = 'expected a CLR Task or ValueTask'
        'import { attribute, target } from "dotnet"; import { ObsoleteAttribute } from "dotnet:System"; export interface I { Value: string } attribute(target.member<I>("Missing"), ObsoleteAttribute());' = 'TS2345'
        'import { attribute, target } from "dotnet"; import { ObsoleteAttribute } from "dotnet:System"; export interface I { f(id: number): string; f(id: string): string } attribute(target.member<I>("f"), ObsoleteAttribute());' = 'ambiguous CLR interface member'
        'import { attribute, target } from "dotnet"; import { ObsoleteAttribute } from "dotnet:System"; export interface I { Value: string } export interface J extends I {} attribute(target.member<J>("Value"), ObsoleteAttribute());' = 'directly declared CLR interface member'
        'import { attribute, target } from "dotnet"; import { ObsoleteAttribute } from "dotnet:System"; export interface I { Value: string } attribute(target.returnValue(target.member<I>("Value")), ObsoleteAttribute());' = 'requires a CLR method'
        'import { ObsoleteAttribute } from "dotnet:System"; export class Bad { @ObsoleteAttribute() get Name(): string { return ""; } @ObsoleteAttribute() set Name(value: string) {} }' = 'Duplicate attribute'
        'import { attribute } from "dotnet"; import { STAThreadAttribute } from "dotnet:System"; export class Bad { get Name(): string { return ""; } set Name(value: string) {} } attribute(Bad.prototype.Name, STAThreadAttribute());' = 'cannot be applied to Property'
        'import { ObsoleteAttribute } from "dotnet:System"; @ObsoleteAttribute({ Unknown: "bad" }) export class Bad {}' = 'TS2769'
        'import { ObsoleteAttribute } from "dotnet:System"; @ObsoleteAttribute({ DiagnosticId: String(1) }) export class Bad {}' = 'must be constants'
        'import { ObsoleteAttribute } from "dotnet:System"; const value = { DiagnosticId: "ID" }; @ObsoleteAttribute({ ...value }) export class Bad {}' = 'expected a named CLR attribute argument'
        'import { ObsoleteAttribute } from "dotnet:System"; @ObsoleteAttribute({ ["DiagnosticId"]: "ID" }) export class Bad {}' = 'expected a named CLR attribute argument'
        'import { attribute, target } from "dotnet"; import { ObsoleteAttribute } from "dotnet:System"; export function run(id: string): void {} attribute(target.parameter(run, "missing"), ObsoleteAttribute());' = 'unknown CLR parameter'
        'import { attribute } from "dotnet"; import { ObsoleteAttribute } from "dotnet:System"; export class C { f(a: string): void; f(a: number): void; f(a: unknown): void {} } attribute(C.prototype.f, ObsoleteAttribute());' = 'ambiguous CLR attribute target'
        'import { attribute } from "dotnet"; import { SerializableAttribute } from "dotnet:System"; export function run(): void {} attribute(run, SerializableAttribute());' = 'cannot be applied to Method'
        'import { attribute } from "dotnet"; import { ObsoleteAttribute } from "dotnet:System"; @ObsoleteAttribute() export class C {} attribute(C, ObsoleteAttribute("twice"));' = 'Duplicate attribute'
        'import { ObsoleteAttribute } from "dotnet:System"; function replace(value: unknown): void {} @replace @ObsoleteAttribute() export class C {}' = 'runtime decorators'
        'import { attribute } from "dotnet"; import { ObsoleteAttribute } from "dotnet:System"; attribute(ObsoleteAttribute, ObsoleteAttribute());' = 'ambiguous CLR attribute target|exported declaration'
        'import { attribute } from "dotnet"; import { ObsoleteAttribute } from "dotnet:System"; export class C { f():void {} } attribute(new C().f, ObsoleteAttribute());' = 'Class.prototype.member'
        'import { attribute, target } from "dotnet"; import { STAThreadAttribute } from "dotnet:System"; attribute(target.assembly, STAThreadAttribute());' = 'cannot be applied to Assembly'
        'import { attribute, target } from "dotnet"; import { STAThreadAttribute as STA } from "dotnet:System"; attribute(target.entryPoint, STA()); attribute(target.entryPoint, STA());' = 'Duplicate attribute'
        'import { STAThreadAttribute } from "dotnet:System"; STAThreadAttribute();' = 'top-level attribute directive'
        'import { attribute, target } from "dotnet"; import { CLSCompliantAttribute } from "dotnet:System"; attribute(target.module, CLSCompliantAttribute(console.log() === undefined));' = 'must be constants'
        'import type { int, Ref } from "dotnet"; import { Span } from "dotnet:System";
/** @dotnet ref struct Config.Unsafe */
export class Unsafe {
    items: Span<int>;
    constructor() {
        const temp: Ref<int> = { value: 42 };
        this.items = new Span<int>(temp);
    }
}' = 'local or out parameter'
        'import type { int, Ref } from "dotnet"; import { Span } from "dotnet:System";
/** @dotnet ref struct Config.Unsafe */
export class Unsafe {
    constructor(public items: Span<int>) {}
    reset(): void {
        const temp: Ref<int> = { value: 42 };
        this.items = new Span<int>(temp);
    }
}' = 'local or out parameter'
        'import type { int } from "dotnet";
/** @dotnet ref struct Config.Borrowed */
export class Borrowed { constructor(public value: int) {} }
/** @dotnet Config.Container */
export class Container { constructor(public field: Borrowed) {} }' = 'cannot be stored in a field'
        'import type { int } from "dotnet";
/** @dotnet struct Config.Spoof
 * @dotnetAttribute System.Runtime.CompilerServices.IsByRefLikeAttribute()
 */
export class Spoof { constructor(public value: int) {} }' = 'requires dedicated CLR metadata'
        'import type { int, Ref, In } from "dotnet";
import type { Span, ReadOnlySpan } from "dotnet:System";

/** @dotnet Config.Windows */
export function first(items: Span<int>): Ref<int> { return items[0]; }

/** @dotnet Config.Windows */
export function view(items: ReadOnlySpan<int>): Ref<int> { return items[0]; }' = 'Cannot use a readonly result as a writable reference'
        'import type { int, Ref } from "dotnet";
import { Span } from "dotnet:System";
/** @dotnet Config.Windows */
export function local(): Ref<int> {
    const temporary: Ref<int> = { value: 1 };
    return new Span<int>(temporary)[0];
}' = 'Cannot return a CLR reference to a local or out parameter'
        'import { Span } from "dotnet:System"; import type { int, Ref } from "dotnet";
/** @dotnet Config.Bad */ export function bad(): Span<int> { const slot: Ref<int> = { value: 5 }; return new Span<int>(slot).Slice(0); }' = 'Cannot return a CLR reference to a local or out parameter'
        'import type { Ref, int } from "dotnet";
import { Span } from "dotnet:System";
/** @dotnet Config.Windows */
export function single(value: Ref<int>): Span<int> { return new Span<int>(value); }
/** @dotnet Config.Windows */
export function leak(): Span<int> {
    const temporary: Ref<int> = { value: 1 };
    return single(temporary).Slice(0);
}' = 'Cannot return a CLR reference to a local or out parameter'
        'import type { Ref, int } from "dotnet";
import { Span } from "dotnet:System";
/** @dotnet Config.Windows */
export function single(value: Ref<int>): Span<int> { return new Span<int>(value); }
/** @dotnet Config.Windows */
export function leak(): Ref<int> {
    const temporary: Ref<int> = { value: 1 };
    return single(temporary).Slice(0)[0];
}' = 'Cannot return a CLR reference to a local or out parameter'
        'import type { Span } from "dotnet:System"; import type { int, Vector } from "dotnet";
/** @dotnet Config.Bad */ export function bad(v: Vector<Span<int>>): int { return v.length; }' = 'cannot be an array element'
        'import { Span } from "dotnet:System"; import type { int } from "dotnet";
/** @dotnet Config.Bad */ export class Bad { constructor(public a: Span<int>) {} }' = 'cannot be stored in a field'
        'import { Span, Nullable_1 as Nullable } from "dotnet:System"; import type { int } from "dotnet";
/** @dotnet Config.Bad */ export function bad(v: Nullable<Span<int>>): boolean {return v.HasValue;}' = 'cannot be a generic type argument'
        'import { Span } from "dotnet:System"; import { box, type int } from "dotnet";
/** @dotnet Config.Bad */ export function bad(a: Span<int>): void { box<Span<int>>(a); }' = 'cannot be a generic method argument'
        'import { ReadOnlySpan } from "dotnet:System"; import type { int } from "dotnet";
/** @dotnet Config.Bad */ export function bad(a: ReadOnlySpan<int>): void { a[0].value++; }' = 'TS2540'
        'import { Span } from "dotnet:System"; import type { int, Out } from "dotnet";
/** @dotnet Config.Bad */ export function bad(a: Out<Span<int>>, b: Span<int>): void { a.value = b; }' = 'Passing a ref struct by reference'
        'import { Span } from "dotnet:System"; import type { int } from "dotnet";
const shared: Span<int> = new Span<int>();
/** @dotnet Config.Bad */ export function bad(): int {return shared.Length;}' = 'cannot be captured'
        'import { ValueTuple_2 as Pair } from "dotnet:System"; import type { NamedTuple, int } from "dotnet";
type A = NamedTuple<Pair<int,string>, ["first", "second"]>;
type B = NamedTuple<Pair<int,string>, ["x", "y"]>;
/** @dotnet */ export class Bad { get Value(): A { return new Pair<int,string>(1,""); } set Value(v: B) {} }' = 'Mismatched tuple names for property Value'
        'import { ValueTuple_2 as Pair } from "dotnet:System"; import type { NamedTuple, int } from "dotnet";
type A = NamedTuple<Pair<int,string>, ["first", "second"]>;
type B = NamedTuple<Pair<int,string>, ["x", "y"]>;
/** @dotnet */ export interface I { Value: A; }
/** @dotnet */ export class Bad implements I { constructor(public Value: B) {} }' = 'Tuple names for Bad.Value must match I.Value'
        'import { ValueTuple_2 as Pair } from "dotnet:System"; import type { NamedTuple, int } from "dotnet";
type A = NamedTuple<Pair<int,string>, ["first", "second"]>;
type B = NamedTuple<Pair<int,string>, ["x", "y"]>;
/** @dotnet */ export interface I { Read(): A; }
/** @dotnet */ export class Bad implements I { Read(): B { return new Pair<int,string>(1,""); } }' = 'exact CLR signature of I.Read'
        'import { ValueTuple_2 as Pair } from "dotnet:System"; import type { NamedTuple, int } from "dotnet";
type A = NamedTuple<Pair<int,string>, ["first", "second"]>;
type B = NamedTuple<Pair<int,string>, ["x", "y"]>;
/** @dotnet */ export class Base { Read(): A { return new Pair<int,string>(1,""); } }
/** @dotnet */ export class Bad extends Base { Read(): B { return new Pair<int,string>(1,""); } }' = 'must match the inherited CLR signature'
        'import {box} from "dotnet"; box<undefined>(undefined);' = 'CLR generic arguments require'
        'import {cast, box} from "dotnet"; cast<{id:number}>(box<number>(4));' = 'CLR generic arguments require'
        'import {box} from "dotnet"; box<number>("abc");' = 'TS2345'
        'import {box, type Ref, type int} from "dotnet"; box<Ref<int>>({value:1});' = 'CLR generic arguments require'
        'import {box} from "dotnet"; import {Func_2 as Func, Object as ClrObject} from "dotnet:System"; new Func<number, ClrObject>(box<number>);' = 'Call box<T>'
        'import { typeOf } from "dotnet"; typeOf<{ id: number }>();' = 'CLR generic arguments require'
        'import { typeOf } from "dotnet"; typeOf();' = 'CLR generic arguments require'
        'import { typeOf } from "dotnet"; import { Func, Type } from "dotnet:System"; new Func<Type>(typeOf<number>);' = 'Call typeOf<T>'
        'import { ValueTuple_1 as One, ValueTuple_8 as Long } from "dotnet:System"; import type { NamedTuple, int } from "dotnet";
type Eight = Long<int, int, int, int, int, int, int, One<int>>;
/** @dotnet */ export function bad(pair: NamedTuple<Eight, ["a", "b", "c", "d", "e", "f", "g", "a"]>): void {}' = 'Invalid or duplicate tuple element name'
        'import { ValueTuple_8 as Long } from "dotnet:System"; import type { NamedTuple, int } from "dotnet";
type Invalid = Long<int, int, int, int, int, int, int, int>;
/** @dotnet */ export function bad(pair: NamedTuple<Invalid, ["a", "b", "c", "d", "e", "f", "g", "h"]>): void {}' = 'last argument of a long tuple'
        'import { ValueTuple_2 as Pair, Memory } from "dotnet:System"; import type { NamedTuple, int } from "dotnet";
/** @dotnet */ export function bad(pair: NamedTuple<Pair<int,string>, ["same", "same"]>): void {}' = 'Invalid or duplicate tuple element name'
        'import { ValueTuple_2 as Pair, Memory } from "dotnet:System"; import type { NamedTuple, int } from "dotnet";
/** @dotnet */ export function bad(pair: NamedTuple<Pair<int,string>, ["short"]>): void {}' = 'Incorrect number of tuple element names'
        'import { ValueTuple_2 as Pair, Memory } from "dotnet:System"; import type { NamedTuple, int } from "dotnet";
/** @dotnet */ export function bad(pair: NamedTuple<Pair<int,string>, ["Rest", null]>): void {}' = 'Invalid or duplicate tuple element name'
        'import { ValueTuple_2 as Pair, Memory } from "dotnet:System"; import type { NamedTuple, int } from "dotnet";
/** @dotnet */ export function bad(pair: NamedTuple<Memory<int>, ["one", "two"]>): void {}' = 'NamedTuple requires System.ValueTuple'
        'import { Nullable_1 as Nullable } from "dotnet:System"; import type { int } from "dotnet"; const bad: Nullable<Nullable<int>> = new Nullable<Nullable<int>>(); console.log(bad.HasValue);' = 'non-nullable value type'
        'import { Task, Task_1 } from "dotnet:System.Threading.Tasks"; const bad: Task_1<string> = Task.FromResult<number>(2);' = 'TS2322'
        'import { IAsyncDisposable } from "dotnet:System"; class Empty implements IAsyncDisposable {}' = 'DisposeAsync'
    }
    foreach ($entry in $invalidFramework.GetEnumerator()) {
        Set-Content "$root/invalid.ts" $entry.Key
        try {
            $ErrorActionPreference = 'Continue'
            $diagnostic = (& dotnet $compiler -r "$framework/System.Runtime.dll" "$root/invalid.ts" "$root/Invalid.dll" 2>&1) -join "`n"
        } finally { $ErrorActionPreference = 'Stop' }
        if (!$LASTEXITCODE -or $diagnostic -notmatch $entry.Value) { throw "Unexpected result for $($entry.Key): $diagnostic" }
    }

    $invalidExports = @{
        'new Position(1, "east").Name = "west";' = 'TS2540'
        'new Wallet(1);' = 'TS2674'
        'new RestrictedChild(9);' = 'TS2674'
        'Wallet.Open(2).balance;' = 'TS2339'
        'Wallet.Open(3).Value = 4;' = 'TS2540'
        'Wallet.Open(3).Read();' = 'TS2445'
    }
    foreach ($entry in $invalidExports.GetEnumerator()) {
        Set-Content "$root/invalid-export.ts" ('import { Position, Wallet, RestrictedChild } from "dotnet:MyLib"; ' + $entry.Key)
        try {
            $ErrorActionPreference = 'Continue'
            $diagnostic = (& dotnet $compiler -r "$client/Lib.dll" "$root/invalid-export.ts" "$root/Invalid.dll" 2>&1) -join "`n"
        } finally { $ErrorActionPreference = 'Stop' }
        if (!$LASTEXITCODE -or $diagnostic -notmatch $entry.Value) { throw "Unexpected result for $($entry.Key): $diagnostic" }
    }

    $invalid = @{
        '/** @dotnet readonly struct */ export class Bad { constructor(public value: number) {} }' = 'cannot declare writable member'
        '/** @dotnet struct */ export class Bad {
    value: number = 0;
    /** @dotnet readonly */
    Update(): void { this.value++; }
}' = 'Cannot modify this in a readonly struct member'
        '/** @dotnet struct */ export class Bad {
    /** @dotnet readonly */
    static Test(): void {}
}' = 'requires a struct instance method'
        '/** @dotnet */ export class Bad {
    /** @dotnet readonly */
    Test(): void {}
}' = 'requires a struct instance method'
        '/** @dotnet struct */ export class Cycle<T> { constructor(public next: Cycle<Cycle<T>>) {} }' = 'CLR struct layout is nested too deeply'
        '/** @dotnet struct */ export class Cycle<T> { constructor(public next: Cycle<T>) {} }' = 'Recursive CLR struct layout'
        '/** @dotnet struct
 * @dotnetAttribute System.Runtime.InteropServices.StructLayoutAttribute("Explicit")
 */
export class Cell<T> { constructor(public value:T) {} }' = 'Generic CLR structs cannot use explicit layout'
        'import type { int } from "dotnet";
/** @dotnet struct Test.Record
 * @dotnetAttribute System.Runtime.InteropServices.StructLayoutAttribute("Explicit")
 */
export class Record {
    x: int = 1;
}' = 'Missing FieldOffsetAttribute'
        'import type { int } from "dotnet";
/** @dotnet struct Test.Record
 * @dotnetAttribute System.Runtime.InteropServices.StructLayoutAttribute("Explicit")
 */
export class Record {
    /** @dotnetAttribute System.Runtime.InteropServices.FieldOffsetAttribute(4) */
    x: string = "";
}' = 'Unaligned managed field'
        'import type { int } from "dotnet";
/** @dotnet struct Test.Record
 * @dotnetAttribute System.Runtime.InteropServices.StructLayoutAttribute("Explicit")
 */
export class Record {
    /** @dotnetAttribute System.Runtime.InteropServices.FieldOffsetAttribute(0) */
    x: string = "";
    /** @dotnetAttribute System.Runtime.InteropServices.FieldOffsetAttribute(4) */
    y: int = 0;
}' = 'overlaps a managed field'
        'import type { int } from "dotnet";
/** @dotnet struct Test.Record
 * @dotnetAttribute System.Runtime.InteropServices.StructLayoutAttribute("Explicit")
 */
export class Record {
    /** @dotnetAttribute System.Runtime.InteropServices.FieldOffsetAttribute(8) */
    x: string = "";
    /** @dotnetAttribute System.Runtime.InteropServices.FieldOffsetAttribute(6) */
    y: int = 0;
}' = 'overlaps a managed field'
        'import type { int } from "dotnet";
/** @dotnet struct Test.Record
 * @dotnetAttribute System.Runtime.InteropServices.StructLayoutAttribute("Explicit")
 */
export class Record {
    /** @dotnetAttribute System.Runtime.InteropServices.FieldOffsetAttribute(0) */
    static x: int = 1;
}' = 'requires an instance field'
        'import type { int } from "dotnet";
/** @dotnet struct Test.Record
 * @dotnetAttribute System.Runtime.InteropServices.StructLayoutAttribute("Explicit")
 */
export class Record {
    /** @dotnetAttribute System.Runtime.InteropServices.FieldOffsetAttribute(-1) */
    x: int = 1;
}' = 'Invalid CLR field offset'
        'import type { int } from "dotnet";
/** @dotnet struct Test.Record
 * @dotnetAttribute System.Runtime.InteropServices.StructLayoutAttribute("Sequential")
 */
export class Record {
    /** @dotnetAttribute System.Runtime.InteropServices.FieldOffsetAttribute(0) */
    x: int = 1;
}' = 'requires an instance field'
        'import type { int } from "dotnet";
/** @dotnet struct Test.Record
 * @dotnetAttribute System.Runtime.InteropServices.StructLayoutAttribute("Sequential", {"Pack":3})
 */
export class Record {
    x: int = 1;
}' = 'Invalid CLR layout option Pack'
        'import type { int } from "dotnet";
/** @dotnet struct Test.Record
 * @dotnetAttribute System.Runtime.InteropServices.StructLayoutAttribute("Sequential", {"Size":-5})
 */
export class Record {
    x: int = 1;
}' = 'Invalid CLR layout option Size'
        'import type { int } from "dotnet";
/** @dotnet struct Test.Record
 * @dotnetAttribute System.Runtime.InteropServices.StructLayoutAttribute("Explicit")
 */
export class Record {
    /** @dotnetAttribute System.Runtime.InteropServices.FieldOffsetAttribute(0)
     * @dotnetAttribute System.Runtime.InteropServices.FieldOffsetAttribute(4) */
    x: int = 1;
}' = 'Duplicate attribute'
        'import type { Vector } from "dotnet";
import type { int } from "dotnet";
/** @dotnet */ export interface ICounter { Inc():int; }
/** @dotnet struct */ export class Counter implements ICounter {constructor(public x:int) {} Inc():int {return ++this.x;} }
/** @dotnet */ export function bad(data: Vector<Counter>): Vector<ICounter> { return data; }' = 'Unsupported conversion between imported CLR classes'
        '/** @dotnet struct */ export class Bad { constructor(public item: Bad) {} }' = 'Recursive CLR struct layout'
        '/** @dotnet */ export class Base {}
/** @dotnet struct */ export class Bad extends Base {}' = 'CLR structs cannot extend'
        "import type { Vector, int } from 'dotnet';`n/** @dotnet */`nexport function invalid(v: Vector<int | null>): void {}" = 'Nullable CLR elements require a reference type'
        'import { Notes } from "dotnet:Example"; const invalid: string = new Notes().Label;' = 'TS2322'
        'import { Notes } from "dotnet:Example"; new Notes().Name = null;' = 'TS2322'
        'import { ObjectCalls } from "dotnet:Example"; const invalid: string = ObjectCalls.TextItems()[0];' = 'TS2322'
        'import { ObjectCalls } from "dotnet:Example"; const invalid: string = ObjectCalls.TextBox().Value;' = 'TS2322'
        'import { ObjectCalls } from "dotnet:Example"; ObjectCalls.Items(undefined);' = 'TS2345'
        'import { ObjectCalls } from "dotnet:Example"; import type { int, Vector } from "dotnet"; const bad: Vector<int> = ObjectCalls.Items();' = 'TS2322'
        'import { ObjectCalls } from "dotnet:Example"; ObjectCalls.Text(undefined);' = 'TS2345'
        'import { ObjectCalls } from "dotnet:Example"; const invalid: string = ObjectCalls.MissingText();' = 'TS2322'
        'import { ObjectCalls } from "dotnet:Example"; ObjectCalls.Pass(undefined);' = 'TS2345'
        'import { ObjectCalls } from "dotnet:Example"; import type { Object as ClrObject } from "dotnet:System"; const illegal: ClrObject = ObjectCalls.Pass(null);' = 'TS2322'
        'import type { Object as ClrObject } from "dotnet:System";
/** @dotnet */ export function wrong(value: ClrObject | undefined): void {}' = 'requires explicit'
        'import type { MeterValue } from "dotnet:Example";
/** @dotnet */ export function wrong(value: MeterValue | null): void {}' = 'CLR null unions require'
        '/** @dotnet */ export interface Item { Price: number; }
const fake: Item | null = { Price: 1 };' = 'does not implement CLR interface'
        'import type { In, Out, Ref, Ptr, int } from "dotnet";
/** @dotnet */ export class Bad { wrong(input: In<int>): Ref<int> {return input;} }' = 'Cannot return a writable reference'
        'import type { In, Out, Ref, Ptr, int } from "dotnet";
/** @dotnet */ export class Bad { bad(): Out<int> {return { value: 1 };} }' = 'cannot return a CLR out'
        'import type { In, Out, Ref, Ptr, int } from "dotnet";
/** @dotnet */ export class Bad { Get(): Ref<int> {const temp: Ref<int> = {value:1}; return temp;} }' = 'Cannot return a CLR reference to a local'
        'import type { In, Out, Ref, Ptr, int } from "dotnet";
/** @dotnet */ export class Bad { Get(slot:Ref<int>): Ref<int> {return slot;} Bad(): Ref<int> {const temp: Ref<int> = {value:1}; return this.Get(temp);} }' = 'Cannot return a CLR reference to a local'
        'import type { In, Out, Ref, Ptr, int } from "dotnet";
/** @dotnet */ export class Bad { constructor(public slot: Ref<int>) {} }' = 'cannot be stored as properties'
        'import type { In, Out, Ref, Ptr, int } from "dotnet";
/** @dotnet */ export class Bad { Test(slot: Out<int>): void {} }' = 'Assign out parameter'
        'import type { In, Out, Ref, Ptr, int } from "dotnet";
/** @dotnet */ export class Bad { Swap(slot: Ptr<int>): Ptr<int> {return slot;} }' = '--allow-unsafe'
        'import type { In, Out, Ref, Ptr, int } from "dotnet";
/** @dotnet */ export class Bad { Set(input: In<int>): void {input.value++;} }' = 'TS2540'
        'import type { Ref, In, int } from "dotnet";
/** @dotnet */ export interface I { F(x: In<int>): void; }
/** @dotnet */ export class C implements I { F(x: Ref<int>): void { x.value++; } }' = 'must implement the exact CLR signature'
        'import type { Ptr, int } from "dotnet";
/** @dotnet */ export interface Unsafe { Next(p: Ptr<int>): Ptr<int>; }' = '--allow-unsafe'
        '/** @dotnet */ export function wrong(/** @dotnetAttribute Example.DeferredAttribute */ input: number): number { return input; }' = 'cannot be applied to Parameter'
        '/** @dotnet */ export class Bad {
 /** @dotnetAttribute Example.ArgumentAttribute("x") */ readonly x: number = 1; }' = 'cannot be applied to Field'
        '/** @dotnet
 * @dotnetAttribute Example.LabelAttribute("bad", 0, true)
 */
export class Bad {}' = 'cannot be applied to Class'
        '/** @dotnet
 * @dotnetAttribute Example.DeferredAttribute
 * @dotnetAttribute Example.DeferredAttribute
 */
export class Bad {}' = 'Duplicate attribute'
        '/** @dotnet
 * @dotnetAttribute Example.Table
 */
export class Bad {}' = 'must be a concrete System.Attribute'
        '/** @dotnet
 * @dotnetAttribute Example.MethodTagAttribute
 */
export class Bad {}' = 'must be a concrete System.Attribute'
        '/** @dotnet
 * @dotnetAttribute Example.UnknownAttribute
 */
export class Bad {}' = 'Unknown attribute type'
        '/** @dotnet
 * @dotnetAttribute Example.LabelAttribute("bad", 2147483648, false)
 */
export function bad(): void {}' = 'matching public constructor'
        '/** @dotnet
 * @dotnetAttribute Example.DetailsAttribute(0.5, [256])
 */
export function bad(): void {}' = 'matching public constructor'
        '/** @dotnet
 * @dotnetAttribute Example.DetailsAttribute(0, [], {"Level":"Missing"})
 */
export function bad(): void {}' = 'Invalid value for attribute member'
        '/** @dotnet
 * @dotnetAttribute Example.DetailsAttribute(0, [], {"Level":-1})
 */
export function bad(): void {}' = 'Invalid value for attribute member'
        '/** @dotnet
 * @dotnetAttribute Example.DetailsAttribute(0, [], {"Shared":1})
 */
export function bad(): void {}' = 'writable public attribute'
        '/** @dotnet
 * @dotnetAttribute Example.DetailsAttribute(0, [], {"Missing":1})
 */
export function bad(): void {}' = 'writable public attribute'
        '/** @dotnet
 * @dotnetAttribute Example.DetailsAttribute(0, [], {"ReadOnly":"bad"})
 */
export function bad(): void {}' = 'writable public attribute'
        '/** @dotnet
 * @dotnetAttribute Example.DetailsAttribute(0, [], {"Category":"a","Category":"b"})
 */
export function bad(): void {}' = 'Duplicate attribute argument'
        '/** @dotnet
 * @dotnetAttribute Example.DetailsAttribute(0, [], {"Labels":["a",2]})
 */
export function bad(): void {}' = 'Invalid value for attribute member'
        '/** @dotnet
 * @dotnetAttribute Example.DetailsAttribute(0, [], {"Mask":18446744073709551616})
 */
export function bad(): void {}' = 'Invalid value for attribute member'
        '/** @dotnet
 * @dotnetAttribute Example.DetailsAttribute(0, [], {"Prefix":"abc"})
 */
export function bad(): void {}' = 'Invalid value for attribute member'
        '/** @dotnet
 * @dotnetAttribute Example.LabelAttribute("bad", "priority", true)
 */
export function bad(): void {}' = 'matching public constructor'
        '/** @dotnet
 * @dotnetAttribute Example.LabelAttribute(x)
 */
export function bad(): void {}' = 'Invalid constant arguments'
        '/** @dotnet
 * @dotnetAttribute Example.LabelAttribute("unfinished"
 */
export function bad(): void {}' = 'Invalid @dotnetAttribute'
        'import { Failure } from "dotnet:Example"; using bad = new Failure("no dispose");' = 'TS2741'
        '/** @dotnet */ export class Bad {
    Dispose(): void {}
    [Symbol.dispose]: () => void = this.Dispose;
}' = 'members need a name'
        '/** @dotnet */ export class Bad {
    /** @dotnet operator */
    static op_Addition(a:number,b:number):number { return a + b; }
}' = 'Invalid operands'
        '/** @dotnet */ export class Bad {
    /** @dotnet operator */
    static op_CheckedAddition(a:Bad,b:Bad):Bad { return a; }
}' = 'requires a matching op_Addition'
        '/** @dotnet */ export class Bad {
    /** @dotnet operator */
    static op_True(a:Bad):boolean {return true;}
}' = 'requires a matching op_False'
        '/** @dotnet */ export class Bad {
    /** @dotnet operator */
    static op_Explicit(a:Bad):Bad {return a;}
}' = 'Invalid operands'
        '/** @dotnet */ export class Bad {
    /** @dotnet operator */
    op_UnaryPlus(a:Bad):Bad {return a;}
}' = 'must be public, static and non-generic'
        '/** @dotnet */ export class Bad {
    /** @dotnet operator */
    static op_Unknown(a:Bad):Bad {return a;}
}' = 'Unsupported CLR operator'
        '/** @dotnet */ export class Bad {
    /** @dotnet operator */
    static op_Implicit(a:Bad):number {return 2;}
    /** @dotnet operator */
    static op_Explicit(a:Bad):number {return 3;}
}' = 'Duplicate conversion'
        '/** @dotnet */ export interface Bad {
    /** @dotnet indexer */
    get_Item(): number;
}' = 'with index parameters'
        '/** @dotnet */ export interface Bad {
    /** @dotnet indexer */
    set_Item(key: number): void;
}' = 'with index parameters'
        '/** @dotnet */ export interface Bad {
    /** @dotnet indexer */
    get_Item(index: number): number;
    /** @dotnet indexer */
    set_Item(index: number, value: string): void;
}' = 'Mismatched indexer accessors'
        '/** @dotnet */ export interface Bad {
    /** @dotnet indexer */
    get_First(index: number): number;
    /** @dotnet indexer */
    get_Last(index: number): number;
}' = 'must use the same name'
        '/** @dotnet */ export interface Bad {
    /** @dotnet indexer */
    get_Item(index: number): number;
    Item: number;
}' = 'conflicts with another member'
        '/** @dotnet */ export class Bad {
    /** @dotnet indexer */
    static get_Item(key: number): number { return key; }
}' = 'with index parameters'
        'import { Handler } from "dotnet:Example";
/** @dotnet */ export class Broken {
    /** @dotnet event */
    add_Changed(h:Handler):void {}
}' = 'requires matching add_ and remove_ methods'
        'import { Handler } from "dotnet:Example";
/** @dotnet */ export class Broken {
    /** @dotnet event */
    add_Changed(h:Handler):void {}
    /** @dotnet event */
    static remove_Changed(h:Handler):void {}
}' = 'requires matching add_ and remove_ methods'
        'import type { int } from "dotnet";
/** @dotnet */ export type Other = (x:int)=>void;
import { Handler } from "dotnet:Example";
/** @dotnet */ export class Broken {
    /** @dotnet event */
    add_Changed(h:Handler):void {}
    /** @dotnet event */
    remove_Changed(h:Other):void {}
}' = 'requires matching add_ and remove_ methods'
        'import { Handler } from "dotnet:Example";
/** @dotnet */ export class Broken {
    /** @dotnet event */
    add_Changed(h:string):void {}
    /** @dotnet event */
    remove_Changed(h:string):void {}
}' = 'with one delegate parameter'
        'import { Handler } from "dotnet:Example";
/** @dotnet */ export class Broken {
    /** @dotnet event */
    add_Changed(h:Handler):void {}
    Changed():void {}
    /** @dotnet event */
    remove_Changed(h:Handler):void {}
}' = 'conflicts with another member'
        'import { Handler } from "dotnet:Example";
/** @dotnet */ export interface I {
    /** @dotnet event */
    add_Changed(h:Handler):void;
    /** @dotnet event */
    remove_Changed(h:Handler):void;
}
/** @dotnet */ export class Missing implements I {
    add_Changed(h:Handler):void {}
    remove_Changed(h:Handler):void {}
}' = 'must implement the exact CLR signature'
        'import type { int, Ref } from "dotnet"; import { Handler } from "dotnet:Example";
/** @dotnet */ export function dangling(input: Ref<int>): Handler { return new Handler((n:int):void=>{input.value=n;}); }' = 'Cannot capture a CLR reference in a delegate'
        'import type { int } from "dotnet"; import { Mapper } from "dotnet:Example";
/** @dotnet */ export function early(): int { const f:Mapper<int,int> = new Mapper<int,int>((n:int):int=>total + n); let total:int = f.Invoke(3); return total; }' = 'Initialize the captured local before constructing a CLR delegate'
        'import { Mapper } from "dotnet:Example"; import type { int } from "dotnet"; new Mapper<int, int>((n: number): number => n);' = 'must match the CLR signature'
        'import { Handler } from "dotnet:Example"; new Handler(async (value: number): Promise<void> => { });' = 'synchronous non-generic lambda'
        '/** @dotnet */ export type A = (n:number)=>number;
/** @dotnet */ export type B = (n:number)=>number;
/** @dotnet */ export function bad(a:A):B {return a;}' = 'Unsupported conversion between imported CLR classes'
        '/** @dotnet */ export type A = (n?:number)=>number;' = 'expected required CLR method parameters'
        '/** @dotnet */ export type A = <T>(n:T)=>T;' = 'Declare any type parameters on the alias'
        '/** @dotnet */ export type Alias = string;' = 'requires a function type alias'
        'import { Signal } from "dotnet:Example"; new Signal().Capture().Invoke("bad");' = 'TS2345'
        'import { Signal } from "dotnet:Example"; const signal: Signal = new Signal(); signal.add_Changed(signal.Format());' = 'TS2741'
        'import { Mapper, Signal } from "dotnet:Example"; new Mapper<string, string>(Signal.Create<string>);' = 'public parameterless constructor'
        'import { Handler } from "dotnet:Example"; new Handler();' = 'TS2554'
        'import { Handler, Receiver } from "dotnet:Example"; new Handler(new Receiver().Wrong);' = 'Wrong must match the CLR signature'
        'import { Handler, Receiver } from "dotnet:Example"; new Handler(new Receiver().Format);' = 'Format must match the CLR signature'
        'import { Handler, Receiver } from "dotnet:Example"; new Handler(new Receiver().Self);' = 'Self must match the CLR signature'
        'import { Handler } from "dotnet:Example"; new Handler(null, 0n);' = 'TS2554'
        'import { Handler, Receiver } from "dotnet:Example"; const method = new Receiver().Add; new Handler(method);' = 'must be called directly'
        'import { Signal } from "dotnet:Example"; new Signal().Capture().BeginInvoke(1);' = 'TS2339'
        'import { Mixed } from "dotnet:Example"; new Mixed(42);' = 'Protected CLR constructor'
        'import { Mixed } from "dotnet:Example";
/** @dotnet */ export class Derived extends Mixed {}
new Derived(42);' = 'Protected CLR constructor'
        'import { Mixed, Factory } from "dotnet:Example";
/** @dotnet */ export class Derived extends Mixed {}
new Factory<Derived>();' = 'outstanding required members'
        'import { Mixed } from "dotnet:Example";
function unused(): void {new Mixed(42);}' = 'Protected CLR constructor'
        'import { Host } from "dotnet:Example";
/** @dotnet */ export function fail(host: Host): void {host["Score"]++;}' = 'Protected CLR member Example.Host.set_Score'
        'import { Host } from "dotnet:Example";
/** @dotnet */ export function fail(host: Host): number {return host["count"];}' = 'Protected CLR member Example.Host.count'
        'import { Host } from "dotnet:Example";
/** @dotnet */ export function fail(host: Host): number {return host.Offset(5);}' = 'TS2445'
        'import { Host } from "dotnet:Example"; import type { int } from "dotnet";
/** @dotnet */ export class Bad extends Host { constructor(){super();} protected override Transform(n:int):int{return n;} Copy(other: Host): int {return other["count"];} }' = 'Protected CLR member Example.Host.count'
        'import { Series } from "dotnet:Example";
/** @dotnet */ export class Derived extends Series {}
new Derived();' = 'TS2555'
        'import { Values } from "dotnet:Example";
/** @dotnet */ export class Derived extends Values {}
new Derived("bad", true);' = 'TS2345'
        'import { NamedItem } from "dotnet:Example";
/** @dotnet */ export class Derived extends NamedItem {}
new Derived();' = 'TS2554'
        'import { NamedItem } from "dotnet:Example";
/** @dotnet */ export class Derived extends NamedItem { constructor() { super({}); } }' = 'TS2741'
        'import { NamedItem, Factory } from "dotnet:Example";
/** @dotnet */ export class Derived extends NamedItem {}
new Factory<Derived>();' = 'outstanding required members'
        'import { Container } from "dotnet:Contracts"; import type { int } from "dotnet";
/** @dotnet */ export class Bad extends Container<int> { override Get():number{return 0;} }' = 'Override Bad.Get must match the inherited CLR signature'
        'import { Empty } from "dotnet:Example"; import type { int } from "dotnet";
/** @dotnet */ export class Bad extends Empty<int> {}' = 'Invalid CLR base type'
        'import { Shelf } from "dotnet:Example"; import type { int } from "dotnet";
/** @dotnet */ export class Bad extends Shelf<int> { override Read(): int {return 0;} }' = 'Cannot override nonvirtual or sealed CLR member Shelf'
        'import type { int } from "dotnet";
/** @dotnet */ export class A<T> { constructor(public Prop: T) {} }
/** @dotnet */ export class B extends A<int> { override Prop: int = 4; }' = 'would hide inherited storage'
        'import { Choices } from "dotnet:Example"; import type { int } from "dotnet";
/** @dotnet */ export class Bad extends Choices<int> { override Choose(x: int): int { return x; } }' = 'Ambiguous CLR override Bad.Choose'
        'import { BaseBox } from "dotnet:Example"; import type { int } from "dotnet";
/** @dotnet */ export class Bad extends BaseBox<int> {}' = 'must implement abstract member BaseBox'
        'import { Intermediate } from "dotnet:Example"; import type { int } from "dotnet";
/** @dotnet */ export class Hidden extends Intermediate { override get Value(): int {return 1;} override set Value(n: int){} }
new Hidden(7);' = 'TS2674'
        'import { Parent } from "dotnet:Example";
/** @dotnet */ export class Derived extends Parent {}
new Derived(false);' = 'TS2769'
        'import { Intermediate, Source } from "dotnet:Example"; import type { int } from "dotnet";
/** @dotnet */ export class Bad extends Intermediate { constructor(n:int){super(n);} }' = 'must implement abstract member Source.get_Value'
        'import { Intermediate, Source } from "dotnet:Example"; import type { int } from "dotnet";
/** @dotnet */ export class Bad extends Intermediate { constructor(n:int){super(n);} override get Value():int{return 1;} }' = 'must implement abstract member Source.set_Value'
        'import { Intermediate, Source } from "dotnet:Example"; import type { int } from "dotnet";
/** @dotnet */ export class Bad extends Source { constructor(n:int){super(n);} override get Value():int{return 1;} override set Value(v:int){} override Read():int{return super.Read();} }' = 'No implementation for abstract method Read'
        'import { Intermediate } from "dotnet:Example"; new Intermediate(1);' = 'TS2674'
        'import { Unit } from "dotnet:Example";
/** @dotnet */ export class Bad extends Unit { constructor() { super(); } }' = 'Invalid CLR base type'
        'import type { int } from "dotnet";
import { Parent } from "dotnet:Example";
/** @dotnet */ export class Bad extends Parent { constructor() { super(1); } override Read(): int { return 3; } }' = 'Cannot override nonvirtual or sealed CLR member Parent.Read'
        'import type { int } from "dotnet";
import { FixedParent } from "dotnet:Example";
/** @dotnet */ export class Bad extends FixedParent { constructor() { super(); } override Value(): int { return 3; } }' = 'Cannot override nonvirtual or sealed CLR member FixedParent.Value'
        'import type { int } from "dotnet";
/** @dotnet */ export class Base { Read(): int {return 1;} }
/** @dotnet */ export class Derived extends Base { constructor(){super();} override Read():number{return 2;} }' = 'Override Derived.Read must match the inherited CLR signature'
        '/** @dotnet */ export class Base { constructor(n:number){} }
/** @dotnet */ export class Derived extends Base { constructor(){let x:number = 1; super(x);} }' = 'call super first'
        '/** @dotnet */ export class Base { constructor(n:number){} }
/** @dotnet */ export class Derived extends Base { constructor(){super(1); super(2);} }' = 'unexpected CLR base constructor call'
        '/** @dotnet */ export class Base { constructor(protected value:number){} }
/** @dotnet */ export class Derived extends Base { constructor(){super(1);} Read(other: Base):number{return other["value"];} }' = 'nonpublic CLR member'
        '/** @dotnet */ export class Hide { private Value:number=3; }
/** @dotnet */ export function read(h:Hide):number{return h["Value"];}' = 'nonpublic CLR member'
        '/** @dotnet */ export class Hide { get Value():number{return 1;} private set Value(n:number){} }
/** @dotnet */ export function write(h:Hide):void{ h["Value"]++; }' = 'nonpublic CLR member'
        '/** @dotnet */ export interface Named { Name:string; }
/** @dotnet */ export class Box<T extends Named> { constructor(public Item:T) {} }
/** @dotnet */ export function bad():Box<string>{return new Box<string>("a");}' = 'TS2344'
        '/** @dotnet */ export class Box<T> { constructor(public Item:T){} }
/** @dotnet */ export function bad():Box<number>{return new Box<string>("a");}' = 'TS2322'
        "/** @dotnet */ export interface Metric { Value: number; }`n/** @dotnet */ export interface Pairer { Keep<A, B extends Metric>(a: A, b: B): B; }`n/** @dotnet */ export class Bad implements Pairer { Keep<X, Y>(x: X, y: Y): Y { return y; } }" = 'exact CLR signature of Pairer.Keep'
        '/** @dotnet */ export class Bad { Echo<T = string>(item: T): T { return item; } }' = 'does not support generic defaults'
        '/** @dotnet */ export class Bad { static Count: number = 1; static get_Count(): number { return 2; } }' = 'Static field Bad.Count conflicts'
        '/** @dotnet */ export class Bad { static Count: number = 1; Count: number = 2; }' = 'Static field Bad.Count conflicts'
        '/** @dotnet */ export class Bad { static f(n: number): number { return n; } f(n: number): number { return n; } }' = 'Duplicate CLR class member Bad.f'
        "import type { int } from 'dotnet';`n/** @dotnet */ export class Bad { get Id(): int {return 1;} set Id(v: number) {} }" = 'CLR accessors for Bad.Id must have the same type'
        "/** @dotnet */ export interface HasId { Id: number; }`n/** @dotnet */ export class Bad implements HasId { get Id(): number {return 1;} }" = 'exact CLR signature of HasId.set_Id'
        '/** @dotnet */ export class Bad { get Id(): number {return 1;} get_Id(): number {return 2;} }' = 'Duplicate CLR class member Bad.get_Id'
        "/** @dotnet */ export interface HasId { Id: number; }`n/** @dotnet */ export class Bad implements HasId { readonly Id: number = 1; }" = 'cannot implement writable property'
        'import type { int } from "dotnet";
        /** @dotnet */ export interface IntValues { Get(): int; }
        /** @dotnet */ export class Bad implements IntValues { constructor(){} Get(): number {return 0;} }' = 'exact CLR signature'
        'import { Similar } from "dotnet:Example"; import type { IValue } from "dotnet:Contracts"; const bad: IValue = new Similar(); console.log(bad.Value);' = 'does not implement CLR interface IValue'
        '/** @dotnet */ export interface Named { Name: string; }
        /** @dotnet */ export interface Entry { Name: string; }
        /** @dotnet */ export interface Lookup<T extends Named> { Item: T; }
        /** @dotnet */ export function lookup(values: Lookup<Entry>): Entry { return values.Item; }' = 'Lookup.*requires.*Named'
        '/** @dotnet */ export interface Contract<T = string> { Value: T; }' = 'does not support generic defaults'
        '/** @dotnet */ export interface Named { Name: string; }
        /** @dotnet */ export interface Lookup<T extends Named> { Item: T; }
        /** @dotnet */ export function lookup(values: Lookup<string>): string { return values.Item; }' = 'TS2344'
        '/** @dotnet */ export interface Duplicate { Read(n: number): string; Read(n: number): number; }' = 'Duplicate CLR interface member'
        '/** @dotnet */ export interface Optional { Read?(): number; }' = 'cannot be optional'
        '/** @dotnet */ export interface Point { x: number; }
        /** @dotnet */ export function bad(): Point { return { x: 1 }; }' = 'conversion between imported CLR classes'
        '/** @dotnet */ export interface Point { readonly x: number; }
        /** @dotnet */ export function bad(p: Point): void { p.x = 2; }' = 'TS2540'
        'interface Base { x: number; }
        /** @dotnet */ export interface Derived extends Base { y: number; }' = 'only extend CLR interfaces'
        '/** @dotnet Lib.C */ export let mutable: number = 1;' = 'exported const'
        '/** @dotnet Lib.C */ export const unknown: number = Math.random();' = 'require scalar literals'
        'import type { byte } from "dotnet";
        /** @dotnet Lib.C */ export const large: byte = 256;' = 'outside the CLR field range'
        '/** @dotnet Lib.C */ export const Child: number = 1;
        /** @dotnet Lib.C+Child */ export function run(): number { return 1; }' = 'conflicts with an @dotnet member'
        '/** @dotnet Lib.C extension */ export const value: number = 3;' = 'Only CLR methods can be extensions'
        '/** @dotnet */ export enum Invalid { Name = "string" }' = 'enum members must be constants'
        '/** @dotnet */ export enum Invalid { Fraction = 0.25 }' = 'enum members must be constants'
        '/** @dotnet */ export enum Invalid { Negative = -1, TooLarge = 0xffffffff }' = 'enum members must be constants'
        '/** @dotnet */ export enum Invalid { Computed = Math.random() }' = 'enum members must be constants'
        '/** @dotnet */ export enum Invalid { value__ }' = 'Invalid CLR enum member'
        '/** @dotnet Lib.Tools+run */ export enum Status { Ok }
        /** @dotnet Lib.Tools */ export function run(): number { return 0; }' = 'conflicts with an @dotnet member'
        'import { Projection, Box } from "dotnet:Example"; import type { int } from "dotnet"; const bad: Projection<Box<int>, number> = new Projection<Box<int>, number>(); bad.Get(new Box<int>(1));' = 'IBox<number>'
        'import { Drawing, Box } from "dotnet:Example"; const bad: Drawing<Box<string>> = new Drawing<Box<string>>();' = 'TS2739'
        'import { Projection, IBox } from "dotnet:Example"; import type { int } from "dotnet";
/** @dotnet */ export function correct<T extends IBox<int>>(item: T): int { return new Projection<T, int>().Get(item); }
/** @dotnet */ export function wrong<T extends IBox<number>>(item: T): int { return new Projection<T, int>().Get(item); }' = 'Projection.*requires.*IBox'
        'import { Factory, Box } from "dotnet:Example"; const bad: Factory<Box<string>> = new Factory<Box<string>>(); bad.Make();' = 'public parameterless constructor'
        'import { ValueHolder } from "dotnet:Example"; new ValueHolder<string>("x");' = 'TS2344'
        'import { RefHolder, ValueBox } from "dotnet:Example"; const bad: RefHolder<ValueBox> = new RefHolder<ValueBox>(new ValueBox(1)); console.log(bad.Item.Value);' = 'requires a reference type'
        'import type { int } from "dotnet"; import { Box, Inventory } from "dotnet:Example"; Inventory.ValueOf<Box<int>, number>(new Box<int>(1));' = 'IBox<number>'
        'import { Box, Inventory } from "dotnet:Example"; Inventory.ValueOf<Box<string>, number>(new Box<string>("x"));' = 'TS2344'
        'import type { Shape } from "dotnet:Contracts"; import { IBox, Box, Unit } from "dotnet:Example"; const mutable: IBox<Shape> = new Box<Unit>(new Unit()); mutable.Value = new Unit();' = 'does not implement CLR interface IBox'
        'import type { Shape } from "dotnet:Contracts"; import { ISink, Sink, Unit } from "dotnet:Example"; const wrong: ISink<Shape> = new Sink<Unit>(); wrong.Accept(new Unit());' = 'does not implement CLR interface ISink'
        'import type { int } from "dotnet"; import { Producer, IProducer } from "dotnet:Example"; const wrong: IProducer<number> = new Producer<int>(1); console.log(wrong.Produce());' = 'does not implement CLR interface IProducer'
        'import { TwoReaders } from "dotnet:Example"; new TwoReaders().Load();' = 'Ambiguous CLR interface'
        'import type { int } from "dotnet"; import { Box, IBox } from "dotnet:Example"; const bad: IBox<string> = new Box<int>(1);' = 'TS2322'
        'import type { int } from "dotnet"; import { BookShelf, Shelf } from "dotnet:Example"; const mismatch: Shelf<int> = new BookShelf();' = 'TS2322'
        'import type { Ref, int } from "dotnet"; import { Box } from "dotnet:Example"; const target: Ref<string> = { value: "" }; new Box<int>(1).Read(target);' = 'TS2345'
        'import type { Ref } from "dotnet"; import { Box, Inventory } from "dotnet:Example"; const slot: Ref<Box<number>> = { value: new Box<number>(1) }; Inventory.Replace(slot);' = 'exact element type'
        'import { Box } from "dotnet:Example"; new Box<string>(1);' = 'TS2345'
        'import { Box } from "dotnet:Example"; import type { int } from "dotnet"; const x: Box<int> = new Box<number>(3.5);' = 'Unsupported conversion between imported CLR classes'
        'import type { Ref } from "dotnet"; import { Device, MeterValue } from "dotnet:Example"; const slot: Ref<MeterValue> = new Device().View; slot.value.Count = 1;' = 'readonly CLR result'
        'import { Device } from "dotnet:Example"; new Device().View.value.Count = 4;' = 'readonly CLR result'
        'import { Money } from "dotnet:Example"; Money.op_Addition(new Money(1), "2");' = 'TS2345'
        'import { Money } from "dotnet:Example"; Money.op_Addition(new Money(1), 2.5);' = 'No exact implicit CLR conversion'
        'import { Money } from "dotnet:Example"; Money.op_Addition(new Money(1), 2147483648);' = 'No exact implicit CLR conversion'
        'import { Receipt } from "dotnet:Example"; Receipt.Ambiguous(42);' = 'TS2769'
        'import { Counter } from "dotnet:Example"; throw new Counter(1);' = 'expected a CLR System.Exception'
        'import { Counter } from "dotnet:Example"; try {} catch (e) { if (!(e instanceof Counter) || e.Value === 0) throw e; }' = 'Expected a CLR System.Exception in catch guard'
        'import { Counter } from "dotnet:Example"; try {} catch (e) { if (!(e instanceof Counter)) throw e; }' = 'Expected a CLR System.Exception in catch guard'
        'import { Invoice } from "dotnet:Example"; new Invoice(1.5);' = 'No exact implicit CLR conversion'
        'import { Money, Receipt } from "dotnet:Example"; Receipt.AmountOnly(new Money(1));' = 'TS2739'
        'import { SourceUnit, TargetUnit } from "dotnet:Example"; TargetUnit.Read(new SourceUnit());' = 'Ambiguous implicit conversion'
        "import type { Ptr } from 'dotnet'; import type { Sample } from 'dotnet:Example';`n/** @dotnet */ export function bad(p: Ptr<Sample>): Sample { return p.value; }" = '--allow-unsafe'
        'import { Device } from "dotnet:Example"; const device: Device = new Device(); device.Original.Count = 3;' = 'readonly CLR field'
        "import { Reading } from 'dotnet:Example'; import type { In } from 'dotnet';`n/** @dotnet */ export function bad(input: In<Reading>): void { input.value.Meter.Value++; }" = 'readonly CLR input'
        "import type { In } from 'dotnet'; import { MeterValue } from 'dotnet:Example';`n/** @dotnet */ export function bad(x: In<MeterValue>): void { x.value.Count = 2; }" = 'readonly CLR input'
        'import { MeterValue, Library } from "dotnet:Example"; Library.Reference<MeterValue>(new MeterValue(3));' = 'requires a reference type'
        'import type { Vector, long } from "dotnet"; import { WideNumbers } from "dotnet:Example"; const wrong: Vector<long> = WideNumbers.Addresses();' = 'TS2322'
        "import type { Ref, long, nint } from 'dotnet';`n/** @dotnet */ export function bad(x: Ref<long>): Ref<nint> { return x; }" = 'TS2322'
        'import type { Vector, long } from "dotnet"; import { WideNumbers } from "dotnet:Example"; const signed: Vector<long> = WideNumbers.Values();' = 'TS2322'
        "import type { ulong } from 'dotnet';`n/** @dotnet */ export function bad(value: ulong = -1n): ulong { return value; }" = 'outside the CLR 64-bit range'
        "import type { ulong } from 'dotnet';`n/** @dotnet */ export function bad(): ulong { return 18446744073709551616n; }" = 'outside the CLR 64-bit range'
        "import type { long } from 'dotnet';`n/** @dotnet */ export function bad(): long { return -9223372036854775809n; }" = 'outside the CLR 64-bit range'
        "import type { long, ulong } from 'dotnet';`n/** @dotnet */ export function bad(a: long, b: ulong): long { return a + b; }" = 'matching long or ulong'
        'import { Buffers } from "dotnet:Example"; Buffers.Allocate();' = '--allow-unsafe'
        "import type { Ptr, int } from 'dotnet';`n/** @dotnet */ export function bad(p: Ptr<int>): int { return p.value; }" = '--allow-unsafe'
        "import { DerivedMeter } from 'dotnet:Example';`n/** @dotnet */ export function sealedBound<T extends DerivedMeter>(x: T): T { return x; }" = 'non-sealed class'
        "import { Meter, Counter } from 'dotnet:Example';`n/** @dotnet */ export function twoBases<T extends Meter & Counter>(x: T): T { return x; }" = 'at most one'
        'import { Vectors } from "dotnet:Example"; Vectors.FirstRow<string>(Vectors.Grid());' = 'TS2345'
        'import { Vectors, Library } from "dotnet:Example"; import type { Vector, int } from "dotnet"; Library.Choose<Vector<int>>(true, Vectors.Numbers(), Vectors.Fractions());' = 'TS2345'
        'import { Meter } from "dotnet:Example"; let item: Meter; console.log(item.Value);' = 'TS2454'
        'import { Vectors } from "dotnet:Example"; import type { Vector } from "dotnet"; const wrong: Vector<number> = Vectors.Singles();' = 'TS2322'
        'import { Vectors } from "dotnet:Example"; import type { Vector, int } from "dotnet"; const wrong: Vector<int> = Vectors.Unsigned();' = 'TS2322'
        "import type { uint } from 'dotnet';`n/** @dotnet */ export function bad(value: uint = -1): uint { return value; }" = 'outside the CLR parameter range'
        'import { Vectors } from "dotnet:Example"; import type { Vector, ushort } from "dotnet"; const wrong: Vector<ushort> = Vectors.Units();' = 'TS2322'
        'import { Vectors } from "dotnet:Example"; import type { Vector } from "dotnet"; const wrong: Vector<number> = Vectors.Permissions();' = 'TS2322'
        'import { Vectors, Access } from "dotnet:Example"; import type { Vector } from "dotnet"; const wrong: Vector<Access> = Vectors.Fractions();' = 'TS2322'
        'import { Vectors, Small } from "dotnet:Example"; import type { Vector } from "dotnet"; const wrong: Vector<Small> = Vectors.Permissions();' = 'TS2322'
        'import { Batch } from "dotnet:Example"; const wrong: string[] = ["x"]; Batch.Last(...wrong);' = 'TS2345'
        'import { Vectors } from "dotnet:Example"; Vectors.Rows(Vectors.Fractions());' = 'TS2345'
        'import { Vectors } from "dotnet:Example"; import type { Vector, sbyte } from "dotnet"; const signed: Vector<sbyte> = Vectors.Bytes();' = 'TS2322'
        'import { Vectors } from "dotnet:Example"; import type { RectangularArray, Vector, int } from "dotnet"; const mixed: Vector<RectangularArray<int, 2>> = Vectors.Cells();' = 'TS2739.*iterator.*length'
        'import { Vectors } from "dotnet:Example"; Vectors.ReadMatrix(Vectors.Grid());' = 'TS2739'
        'import { Vectors } from "dotnet:Example"; Vectors.Matrix().Get(1);' = 'TS2554'
        'import { Vectors } from "dotnet:Example"; Vectors.Matrix().Set(0,0,false);' = 'TS2345'
        'import { Vectors } from "dotnet:Example"; Vectors.Grid()[0] = Vectors.Fractions();' = 'TS2322'
        'import type { Vector } from "dotnet"; import { DerivedMeter, Meter } from "dotnet:Example"; function bad(x: Vector<Meter>): Vector<DerivedMeter> { return x; }' = 'TS2322'
        'import { Vectors } from "dotnet:Example"; Vectors.Same([1,2], Vectors.Numbers());' = 'TS2741'
        'import { Vectors } from "dotnet:Example"; Vectors.Same(Vectors.Fractions(), Vectors.Numbers());' = 'TS2345'
        'import { Vectors } from "dotnet:Example"; Vectors.Numbers().length = 5;' = 'TS2540'
        'import { Vectors } from "dotnet:Example"; Vectors.Numbers()[0] = "bad";' = 'TS2322'
        '/** @dotnet */ export function unrepresentable(a: number = Math.random()): number { return a; }' = 'require scalar literals'
        'import { ObjectCalls, Notes } from "dotnet:Example"; const wrong: Notes = ObjectCalls.Optional<Notes>();' = 'TS2322'
        '/** @dotnet Test.Constrained */ export function ambiguous<T>(value: T | null): T | null { return value; }' = 'requires a base class constraint'
        '/** @dotnet Test.Entry */ export interface Entry { name: string; }
/** @dotnet Test.Constrained */ export function ambiguous<T extends Entry>(value: T | null): T | null { return value; }' = 'requires a base class constraint'
        '/** @dotnet */ export function middle(a: number = 1, b: number): number { return b; }' = 'defaults must be trailing'
        "import type { byte } from 'dotnet';`n/** @dotnet */ export function overflow(a: byte = 256): byte { return a; }" = 'outside the CLR parameter range'
        '/** @dotnet Example.Tools extension */ export function noReceiver(a: number = 1): number { return a; }' = 'receiver cannot have a default'
        'import { Callers } from "dotnet:Example"; Callers.Describe(1, false);' = 'TS2345'
        'import { Callers } from "dotnet:Example"; Callers.Label("test", 1);' = 'TS2345'
        'import { $class as Widget } from "dotnet:Example"; new Widget(1).$switch();' = 'import the .NET extension method'
        'console.log("x".Wrap());' = 'import the .NET extension method'
        'import { Counter } from "dotnet:Example"; new Counter().Add("label");' = 'import the .NET extension method'
        'import { Counter } from "dotnet:Example"; new Counter().Reset(3);' = 'import the .NET extension method'
        'import type { Extras } from "dotnet:Example"; console.log("x".Wrap());' = 'import the .NET extension method'
        'import * as E from "dotnet:Example"; console.log("x".Wrap());' = 'ambiguous .NET extension method'
        'import { Extras, Counter } from "dotnet:Example"; console.log(new Counter(1).Side());' = 'TS2769|TS2684'
        'import * as E from "dotnet:Example"; console.log(new E.Pair().Side());' = 'ambiguous .NET extension method'
        '/** @dotnet Sample.Extensions extension */ export function empty(): number { return 1; }' = 'requires a receiver'
        '/** @dotnet Sample.Outer+Inner extension */ export function nested(x: number): number { return x; }' = 'top-level class'
        'import { Item } from "dotnet:Example"; new Item(2);' = 'TS2559'
        'import { Item } from "dotnet:Example"; new Item(2, {Name:"x"});' = 'TS2741'
        'import { Item } from "dotnet:Example"; new Item(2, {Rank:1});' = 'TS2741'
        'import { Item } from "dotnet:Example"; new Item().Size = 3;' = 'TS2540'
        'import { Item } from "dotnet:Example"; new Item(2, {Name:"x", Rank:false});' = 'TS2322'
        'import { Item } from "dotnet:Example"; new Item(2, {} as any);' = 'requires a trailing object literal'
        'import { Narrow } from "dotnet:Example"; Narrow.Ambiguous(1);' = 'No unique CLR overload'
        'import { NamedPolicy, Policy } from "dotnet:Example"; const p: Policy = new NamedPolicy();' = 'TS2741'
        'import { Batch } from "dotnet:Example"; Batch.Kind();' = 'TS2555'
        'import { Numeric } from "dotnet:Example"; Numeric.Series("empty");' = 'TS2555'
        'import { Numeric } from "dotnet:Example"; import type { int } from "dotnet"; const bad: boolean = Numeric.Pick(1 as int);' = 'TS2322'
        'import { MixedIndex } from "dotnet:Example"; new MixedIndex()[1];' = 'ambiguous CLR indexer result'
        'import { MixedIndex } from "dotnet:Example"; import type { int } from "dotnet"; new MixedIndex()[1 as int] = true;' = 'TS2322'
        'import { Batch } from "dotnet:Example"; Batch.First(1);' = 'TS2345'
        'import { Signals } from "dotnet:Example"; Signals.Done = 1;' = 'TS2322'
        'import { WideNumbers, OtherWide } from "dotnet:Example"; WideNumbers.Accept(OtherWide.Zero);' = 'TS2345'
        'import { WideNumbers, WideMask } from "dotnet:Example"; import type { Ref } from "dotnet"; const bits: Ref<WideMask> = { value: WideMask.High }; WideNumbers.Clear(bits);' = 'TS2345'
        'import { Settings } from "dotnet:Example"; Settings.Ambiguous(1);' = 'No unique CLR overload'
        'import { ReadOnlyTable } from "dotnet:Example"; /** @dotnet */ export function bad<T extends ReadOnlyTable>(x:T):void { x[0]="bad"; }' = 'TS2542'
        'import type { Ref, Vector } from "dotnet"; import { References, DerivedMeter, Vectors } from "dotnet:Example"; const x: Ref<Vector<DerivedMeter>> = {value: Vectors.Meters()}; References.ReplaceMeters(x);' = 'exact element type'
        'import { References } from "dotnet:Example"; import type { Ref } from "dotnet"; const x: Ref<number> = {value: 0}; References.Change(x,x);' = 'TS2345'
        'import type { Ref, int } from "dotnet"; const x: Ref<int> = {value: 1}; let y: Ref<int> = x;' = 'const binding initialized'
        'import { References } from "dotnet:Example"; import type { Ref, int } from "dotnet"; const bad: Ref<int> = References.Current; References.Change(bad, bad);' = 'readonly result'
        "import { References } from 'dotnet:Example'; import type { Ref, int } from 'dotnet';`n/** @dotnet */ export function bad(): Ref<int> { const x: Ref<int> = {value: 7}; return References.Identity<int>(References.Identity<int>(x)); }" = 'local or out parameter'
        "import { References } from 'dotnet:Example'; import type { Ref, int } from 'dotnet';`n/** @dotnet */ export function bad(): Ref<int> { return References.Current; }" = 'readonly result'
        'import type { Ref, int } from "dotnet"; const x: Ref<int> = {value: 1}; function read(): number { return x.value; } console.log(read());' = 'Cannot capture a CLR reference'
        "import type { In, int } from 'dotnet';`n/** @dotnet */ export function bad(x: In<int>): void { x.value++; }" = 'TS2540'
        "import type { In, int } from 'dotnet'; import { References } from 'dotnet:Example';`n/** @dotnet */ export function bad(x: In<int>): void { References.Change(x, x); }" = 'writable reference'
        "import type { Out, int } from 'dotnet';`n/** @dotnet */ export function bad(x: Out<int>): void { x.value++; }" = 'before reading'
        "import type { Out, int } from 'dotnet';`n/** @dotnet */ export function bad(x: Out<int>, flag: boolean): void { if (flag) x.value = 1; }" = 'before returning'
        "import type { Ref, int } from 'dotnet';`n/** @dotnet */ export function bad(): Ref<int> { const x: Ref<int> = { value: 1 }; return x; }" = 'local or out parameter'
        "import type { Out, Ref, int } from 'dotnet';`n/** @dotnet */ export function bad(x: Out<int>): Ref<int> { x.value = 1; return x; }" = 'local or out parameter'
        "import type { In, Ref, int } from 'dotnet';`n/** @dotnet */ export function bad(x: In<int>): Ref<int> { return x; }" = 'writable reference'
        'import type { Ref, int } from "dotnet"; function escape(x: Ref<int>): Ref<int> { return x; }' = 'cannot return a CLR ref'
        'import { Library } from "dotnet:Example"; const invalid: string = Library.Absent;' = 'TS2322'
        'import { ReadOnlyTable } from "dotnet:Example"; new ReadOnlyTable()[0] = "bad";' = 'TS2542'
        'import { Hidden } from "dotnet:Example.Library"; new Hidden();' = 'TS2305'
        'import { GlobalContainer } from "dotnet:"; import { Box } from "dotnet:Example.Library"; new GlobalContainer().Read(new Box(1));' = 'TS2741'
        'import { Run as execute } from "dotnet:Example.NativeOnly"; execute();' = '(?s)TS2307.*Example\.NativeOnly\.Run\(delegate\* unmanaged.*Consumer\.dll.*parameter 1'
        'import { Write as fill } from "dotnet:Example.MixedApi"; fill();' = '(?s)TS2305.*Example\.MixedApi\.Write\(System\.Span<Byte>\).*Consumer\.dll.*parameter 1'
        'import * as Api from "dotnet:Example.MixedApi"; Api.Write();' = '(?s)TS2339.*MixedApi\.Write.*Span<Byte>'
        'import { MixedApi } from "dotnet:Example"; new MixedApi().Items();' = '(?s)TS2339.*System\.ReadOnlySpan<Int32> Example\.MixedApi\.Items.*Consumer\.dll.*return type'
        'import { MixedApi } from "dotnet:Example"; const x = new MixedApi().Callback;' = '(?s)TS2339.*delegate\*<Int32, Int32> Example\.MixedApi\.Callback.*Consumer\.dll.*field type'
        'import { Read } from "dotnet:Example.MixedApi"; Read("bad");' = '(?s)TS2345.*Example\.MixedApi\.Read\(System\.ReadOnlySpan<Byte>\).*Consumer\.dll'
        'import { MixedApi } from "dotnet:Example"; class Other {} new Other().Items();' = '(?s)^(?!.*Consumer\.dll).*TS2339'
        'import * as Missing from "dotnet:Example.NativeOnly"; Missing.Run();' = '(?s)TS2307.*Example\.NativeOnly\.Run\(delegate\* unmanaged.*Consumer\.dll.*parameter 1'
        'import { Library } from "dotnet:Example"; Library.Conflict();' = '(?s)TS2554.*Consumer.*ambiguous overloads.*Example\.Library\.Conflict.*optional arguments'
        'import { Library } from "dotnet:Example"; Library.Caller("invalid");' = 'TS2345'
        'import { Library } from "dotnet:Example"; Library.Format("hello", undefined);' = 'TS2345'
        '/** @dotnet */ function local(a: number): number { return a; }' = 'exported'
        '/** @dotnet */ export function missing(a: string[]): number { return a.length; }' = 'explicit int'
        '/** @dotnet */ export function bad<T,U>(a:T,b:U):T { a=b; return a; }' = 'TS2322'
        '/** @dotnet */ export function constrained<T extends number>(x: T): T { return x; }' = 'generic constraints'
        '/** @dotnet */ export function invalid(value: void): void {}' = 'only valid as a return type'
        'import { Numeric } from "dotnet:Example"; import type { int } from "dotnet"; Numeric.Mixed(1 as int, 1 as int);' = 'No unique CLR overload'
        'import { PartialIndex } from "dotnet:Example"; import type { int } from "dotnet"; new PartialIndex()[1 as int] = 1;' = 'Read-only CLR indexer'
        'import { PartialIndex } from "dotnet:Example"; import type { int } from "dotnet"; new PartialIndex()[1 as int]++;' = 'Read-only CLR indexer'
        'import { Restricted } from "dotnet:Example.Library"; Restricted<string>("x");' = 'TS2344'
        'import { Library } from "dotnet:Example"; Library.Reference<number>(1);' = 'TS2344'
        'import { Library, Similar } from "dotnet:Example"; Library.Measure(new Similar());' = 'Measure.*requires.*IValue'
        'import { Library, OptionalOnly } from "dotnet:Example"; Library.Make<OptionalOnly>();' = 'public parameterless constructor'
        'import { Library, NamedItem } from "dotnet:Example"; Library.Make<NamedItem>();' = 'outstanding required members'
        'import { Library } from "dotnet:Example"; Library.Make<string>();' = 'public parameterless constructor'
        'import { Describe } from "dotnet:Example.Library"; Describe(false);' = 'TS2769'
        'import { Choose } from "dotnet:Example.Library"; Choose(true, {}, {});' = 'CLR generic arguments'
        'import { Print } from "dotnet:Example.Library"; const p = Print; p("text");' = 'must be called directly'
        'import * as E from "dotnet:Example"; const p = E.Library.Print; p("text");' = 'must be called directly'
        'import { Library } from "dotnet:Example"; Library.Describe(false);' = 'TS2769'
        'import * as E from "dotnet:Example"; E.Library.Missing();' = 'TS2339'
        'import { Counter } from "dotnet:Example"; new Counter("bad");' = 'TS2345'
        'import { Counter, Holder } from "dotnet:Example"; declare const fake: Pick<Counter, keyof Counter>; new Holder(fake);' = 'TS2741'
        'import { Counter } from "dotnet:Example"; new Counter().Start = 4;' = 'TS2540'
        'import { Counter } from "dotnet:Example"; Counter.Default = 4;' = 'TS2540'
        'import { Counter } from "dotnet:Example"; Counter.Limit = 4;' = 'TS2540'
        'import { Shape } from "dotnet:Contracts"; new Shape();' = 'TS2674'
        'import { IValue } from "dotnet:Contracts"; const value: IValue = { Value: 3 };' = 'does not implement CLR interface IValue'
        'import { Square, Unit } from "dotnet:Example"; const wrong: Unit = new Square(2);' = 'TS2741'
        'import { Batch, Vectors } from "dotnet:Example"; new Batch().Score(0, ...Vectors.Labels());' = 'TS2345'
        'import { ICounts } from "dotnet:Example"; ICounts.Limit = 2;' = 'TS2540'
        'import { ICounts } from "dotnet:Example"; function bad(x: ICounts): number { return x.Count; }' = 'TS2339'
        'import { Counter } from "dotnet:Example"; new Counter().Changed = false;' = 'TS2540'
        'import { Counter } from "dotnet:Example"; const f = new Counter().Reset; f();' = 'must be called directly'
        '/** @dotnet */ export function optional(a?: number): number { return a ?? 1; }' = 'required parameters'
        '/** @dotnet Lib.A++B */ export function f(): number { return 1; }' = 'Invalid CLR name'
        '/** @dotnet Lib+A.B */ export function f(): number { return 1; }' = 'Invalid CLR name'
        '/** @dotnet Program+B */ export function f(): number { return 1; }' = 'Invalid CLR name'
        "/** @dotnet Lib.A+B */ export function f(): number { return 1; }`n/** @dotnet Lib.A */ export function B(): number { return 2; }" = 'conflicts with an @dotnet member'
    }
    Set-Content "$root/duplicate.ts" @'
/** @dotnet Shared.Math */
export function same(value: number): number { return value; }
'@
    $invalid["import './duplicate';`n/** @dotnet Shared.Math */`nexport function same(input: number): string { return 'duplicate'; }"] = 'Duplicate @dotnet export'
    foreach ($entry in $invalid.GetEnumerator()) {
        Set-Content "$root/invalid.ts" "const state: number = 42;`n$($entry.Key)"
        try {
            $ErrorActionPreference = 'Continue'
            $diagnostic = (& dotnet $compiler -r "$client/Consumer.dll" "$root/invalid.ts" "$root/Invalid.dll" 2>&1) -join "`n"
        } finally {
            $ErrorActionPreference = 'Stop'
        }
        if (!$LASTEXITCODE -or $diagnostic -notmatch $entry.Value) { throw "Unexpected result for $($entry.Key): $diagnostic" }
    }
} finally {
    Pop-Location
}
