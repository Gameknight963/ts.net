param([switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-callback-fallbacks-' + [guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($scratch) | Out-Null
[IO.File]::WriteAllText((Join-Path $scratch 'package.json'), '{"type":"commonjs"}')
Push-Location $root
try {
    if (-not $SkipBuild) {
        dotnet build compiler/Tsnet.Compiler.csproj -c Release --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Compiler build failed' }
        dotnet build runtime/Tsnet.Runtime.csproj -c Release --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Runtime build failed' }
    }
    $compiler = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.dll'
    $config = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.runtimeconfig.json'
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $scratch
    $positive = @('mlir-closed-callback-fallback', 'mlir-side-effect-callback-fallback',
        'mlir-typed-shared-constructor-options')
    $negative = @('mlir-null-callback-fallback', 'mlir-reassigned-callback-fallback')
    foreach ($name in $positive + $negative) {
        $source = "tests/$name.ts"
        tsc.cmd $source --strict --target ES2022 --module commonjs --outDir "$scratch/node"
        if ($LASTEXITCODE) { throw "TypeScript check failed: $name" }
        $expected = (& node "$scratch/node/$name.js") -join "`n"
        if ($LASTEXITCODE) { throw "Node failed: $name" }

        dotnet $compiler --emit-mlir "$scratch/$name-default.mlir" $source "$scratch/$name-default.dll"
        if ($LASTEXITCODE) { throw "Default compilation failed: $name" }
        $actual = (& dotnet exec --runtimeconfig $config "$scratch/$name-default.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "Default output differs from Node: $name" }

        $ErrorActionPreference = 'Continue'
        dotnet $compiler --no-dynamic --emit-mlir "$scratch/$name-typed.mlir" $source "$scratch/$name-typed.dll" 2> "$scratch/$name-rejection.txt"
        $typedExit = $LASTEXITCODE
        $ErrorActionPreference = 'Stop'
        if ($negative.Contains($name)) {
            if (-not $typedExit) { throw "An unproved callback fallback used the typed path: $name" }
            continue
        }
        if ($typedExit) { throw "A proved callback fallback rejected typed output: $name" }
        $ir = [IO.File]::ReadAllText("$scratch/$name-typed.mlir")
        if ($ir -cne [IO.File]::ReadAllText("$scratch/$name-default.mlir") -or
            -not $ir.Contains('"tsnet.clr_record_new"') -or
            $ir.Contains('func.call @__tsnet_create_class(')) {
            throw "A callback fallback did not share direct class code: $name"
        }
        $actual = (& dotnet exec --runtimeconfig $config "$scratch/$name-typed.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "Typed output differs from Node: $name" }
        dotnet $compiler --no-dynamic --no-optimize $source "$scratch/$name-unoptimized.dll"
        if ($LASTEXITCODE) { throw "Unoptimized compilation failed: $name" }
        $actual = (& dotnet exec --runtimeconfig $config "$scratch/$name-unoptimized.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "Unoptimized output differs from Node: $name" }
    }
    Write-Output 'Proved callback fallbacks pass Node and paired-mode checks; unproved callsites retain compatibility.'
}
finally {
    Pop-Location
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([IO.Path]::DirectorySeparatorChar)
    $target = [IO.Path]::GetFullPath($scratch)
    if (-not $target.StartsWith($tempRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Temporary test directory is outside the system temp directory'
    }
    Remove-Item -LiteralPath $target -Recurse -Force
}
