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
    $expected = (& node -e 'const max = 2147483647; for (const n of [(max+1)|0, max+1, Math.imul(max,max), Math.trunc(-17/5), -17%5, max+0.5]) console.log(n)') -join "`n"
    if ($LASTEXITCODE) { throw 'Node reference failed' }

    foreach ($mode in 'default', 'typed', 'debug') {
        $output = Join-Path $root $mode
        [IO.Directory]::CreateDirectory($output) | Out-Null
        $options = @()
        if ($mode -eq 'typed') { $options += '--no-dynamic' }
        if ($mode -eq 'debug') { $options += '--debug', '--no-optimize' }
        dotnet $compiler @options -p $source --emit-mlir "$output/Lib.mlir" "$source/main.ts" "$output/Lib.dll"
        if ($LASTEXITCODE) { throw "Compilation failed: $mode" }
        Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $output -Force
        $actual = (& dotnet exec --runtimeconfig $runtime "$output/Lib.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "Unexpected $mode output: $actual" }
    }
    if ((Get-FileHash "$root/default/Lib.mlir").Hash -ne (Get-FileHash "$root/typed/Lib.mlir").Hash) {
        throw 'Default and --no-dynamic output differ'
    }

    # Compile the C# client once and swap the referenced assembly without recompiling.
    dotnet build $source -c Release -v:q -m:1 -p:UseSharedCompilation=false "-p:LibraryDirectory=$root/default"
    if ($LASTEXITCODE) { throw 'C# consumer build failed' }
    $client = "$source/bin/Release/net10.0"
    foreach ($mode in 'default', 'typed', 'debug') {
        Copy-Item "$root/$mode/Lib.dll" $client -Force
        dotnet "$client/Consumer.dll"
        if ($LASTEXITCODE) { throw "C# call failed: $mode" }
    }

    $invalid = @{
        '/** @dotnet */ function local(a: number): number { return a; }' = 'exported'
        '/** @dotnet */ export function missing(a: string[]): number { return a.length; }' = 'explicit int'
        '/** @dotnet */ export function constrained<T extends number>(x: T): T { return x; }' = 'generic constraints'
        '/** @dotnet */ export function optional(a?: number): number { return a ?? 1; }' = 'required parameters'
        '/** @dotnet */ export function read(): number { return state; }' = 'module initialization'
        '/** @dotnet Lib.A++B */ export function f(): number { return 1; }' = 'Invalid CLR name'
        '/** @dotnet Lib+A.B */ export function f(): number { return 1; }' = 'Invalid CLR name'
        '/** @dotnet Program+B */ export function f(): number { return 1; }' = 'Invalid CLR name'
        "/** @dotnet Lib.A+B */ export function f(): number { return 1; }`n/** @dotnet Lib.A */ export function B(): number { return 2; }" = 'conflicts with an @dotnet method'
    }
    foreach ($entry in $invalid.GetEnumerator()) {
        Set-Content "$root/invalid.ts" "const state: number = 42;`n$($entry.Key)"
        try {
            $ErrorActionPreference = 'Continue'
            $diagnostic = (& dotnet $compiler "$root/invalid.ts" "$root/Invalid.dll" 2>&1) -join "`n"
        } finally {
            $ErrorActionPreference = 'Stop'
        }
        if (!$LASTEXITCODE -or $diagnostic -notmatch $entry.Value) { throw "Unexpected result for $($entry.Key): $diagnostic" }
    }
} finally {
    Pop-Location
}
