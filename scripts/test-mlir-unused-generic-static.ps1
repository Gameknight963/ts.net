param([switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-unused-static-' + [guid]::NewGuid().ToString('N'))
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
    foreach ($name in @('mlir-typed-unused-generic-static', 'mlir-unused-generic-static-direct',
        'mlir-unused-generic-static-alias', 'mlir-unused-generic-static-constructor')) {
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
        if ($name -ne 'mlir-typed-unused-generic-static') {
            if (-not $LASTEXITCODE) { throw "A reachable generic static member was omitted: $name" }
            continue
        }
        if ($LASTEXITCODE) { throw 'The unused static member blocked the typed class' }
        $ir = [IO.File]::ReadAllText("$directory/typed.mlir")
        if ($ir -cne [IO.File]::ReadAllText("$directory/default.mlir")) {
            throw 'Typed and default modes emitted different IR'
        }
        if ($ir.Contains('func.func private @Box_same') -or
            -not $ir.Contains('"tsnet.clr_record_read"') -or
            $ir.Contains('func.call @__tsnet_resolve_this(')) {
            throw 'The unused static method did not leave a plain CLR class'
        }
        $actual = (& dotnet exec --runtimeconfig $config "$directory/typed.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw 'Typed output differs from Node' }
        dotnet $compiler --no-dynamic --no-optimize $source "$directory/unoptimized.dll"
        if ($LASTEXITCODE) { throw 'Unoptimized typed compilation failed' }
        $actual = (& dotnet exec --runtimeconfig $config "$directory/unoptimized.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw 'Unoptimized typed output differs from Node' }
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
