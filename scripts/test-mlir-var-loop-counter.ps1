param([switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-var-loop-' + [guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($scratch) | Out-Null
try {
    if (-not $SkipBuild) {
        dotnet build compiler/Tsnet.Compiler.csproj -c Release --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Compiler build failed' }
        dotnet build runtime/Tsnet.Runtime.csproj -c Release --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Runtime build failed' }
    }
    $compiler = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.dll'
    $config = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.runtimeconfig.json'
    foreach ($name in @('mlir-typed-var-loop-counter', 'mlir-typed-var-heapify',
        'mlir-var-loop-counter-fallback')) {
        $source = "tests/$name.ts"
        $directory = Join-Path $scratch $name
        [IO.Directory]::CreateDirectory($directory) | Out-Null
        Copy-Item 'runtime/bin/Release/net10.0/Tsnet.Runtime.dll' $directory
        tsc.cmd $source --strict --target ES2022 --module commonjs --outDir "$directory/node"
        if ($LASTEXITCODE) { throw "TypeScript check failed: $name" }
        $expected = (& node "$directory/node/$name.js") -join "`n"
        if ($LASTEXITCODE) { throw "Node failed: $name" }
        dotnet $compiler --emit-mlir "$directory/default.mlir" $source "$directory/default.dll"
        if ($LASTEXITCODE) { throw "Default compilation failed: $name" }
        $actual = (& dotnet exec --runtimeconfig $config "$directory/default.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "Default output differs from Node: $name" }

        $ErrorActionPreference = 'Continue'
        dotnet $compiler --no-dynamic --emit-mlir "$directory/typed.mlir" $source "$directory/typed.dll" 2> "$directory/rejection.txt"
        $ErrorActionPreference = 'Stop'
        if ($name -eq 'mlir-var-loop-counter-fallback') {
            if (-not $LASTEXITCODE) { throw 'A read before the numeric seed was accepted' }
            continue
        }
        if ($LASTEXITCODE) { throw "The typed var loop was rejected: $name" }
        $ir = [IO.File]::ReadAllText("$directory/typed.mlir")
        if ($ir -cne [IO.File]::ReadAllText("$directory/default.mlir")) {
            throw "Typed and default modes emitted different IR: $name"
        }
        $methodName = if ($name -eq 'mlir-typed-var-heapify') { 'Heap_heapify' } else { 'sum' }
        $method = [regex]::Match($ir, '(?ms)^  func.func (?:private )?@' + $methodName + '_f\d+.*?(?=^  func.func|\z)').Value
        if (-not $method.Contains('memref<1xf64>') -or
            $method.Contains('func.call @__tsnet_box_number(') -or
            $method.Contains('func.call @__tsnet_frame_read_slot(')) {
            throw "The var counter did not use primitive local storage: $name"
        }
        $actual = (& dotnet exec --runtimeconfig $config "$directory/typed.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "Typed output differs from Node: $name" }
        dotnet $compiler --no-dynamic --no-optimize $source "$directory/unoptimized.dll"
        if ($LASTEXITCODE) { throw "Unoptimized compilation failed: $name" }
        $actual = (& dotnet exec --runtimeconfig $config "$directory/unoptimized.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "Unoptimized output differs from Node: $name" }
    }
    $global:LASTEXITCODE = 0
} finally {
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
    $resolved = [IO.Path]::GetFullPath($scratch)
    if (-not $resolved.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to remove a directory outside the temporary root: $resolved"
    }
    Remove-Item -LiteralPath $resolved -Recurse -Force
    Pop-Location
}
