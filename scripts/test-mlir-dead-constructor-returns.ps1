param([switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-dead-returns-' + [guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($scratch) | Out-Null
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
    foreach ($name in @('mlir-dead-constructor-return', 'mlir-live-constructor-return')) {
        $directory = Join-Path $scratch $name
        [IO.Directory]::CreateDirectory($directory) | Out-Null
        Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory
        $source = "tests/$name.ts"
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
        $typedExit = $LASTEXITCODE
        $ErrorActionPreference = 'Stop'
        if ($name -eq 'mlir-live-constructor-return') {
            if (-not $typedExit) { throw 'A reachable constructor value return used the typed class path' }
            continue
        }
        if ($typedExit) { throw 'An unreachable constructor return blocked the typed class path' }
        $ir = [IO.File]::ReadAllText("$directory/typed.mlir")
        if ($ir -cne [IO.File]::ReadAllText("$directory/default.mlir") -or
            -not $ir.Contains('"tsnet.clr_record_new"') -or
            $ir.Contains('func.call @__tsnet_resolve_this(') -or
            $ir.Contains('func.call @__tsnet_create_class(')) {
            throw 'Default and --no-dynamic modes did not share the direct class code'
        }
        $actual = (& dotnet exec --runtimeconfig $config "$directory/typed.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw 'Typed output differs from Node' }
        dotnet $compiler --no-dynamic --no-optimize $source "$directory/unoptimized.dll"
        if ($LASTEXITCODE) { throw 'Unoptimized typed compilation failed' }
        $actual = (& dotnet exec --runtimeconfig $config "$directory/unoptimized.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw 'Unoptimized typed output differs from Node' }
    }
    Write-Output 'Dead constructor returns pass Node and paired-mode checks; live returns retain compatibility.'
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
