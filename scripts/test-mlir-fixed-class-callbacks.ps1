param([switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-fixed-callback-' + [guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($scratch) | Out-Null
try {
    if (-not $SkipBuild) {
        dotnet build compiler/Tsnet.Compiler.csproj -c Release --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Compiler build failed' }
    }
    $compiler = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.dll'
    $config = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.runtimeconfig.json'
    foreach ($name in @('mlir-typed-fixed-class-callback', 'mlir-typed-multiple-class-callbacks',
        'mlir-typed-class-array-callbacks',
        'mlir-typed-class-array-callback-optional',
        'mlir-typed-class-optional-callback-field',
        'mlir-typed-class-optional-callback-identity',
        'mlir-typed-class-delegate-field',
        'mlir-typed-class-callback-local-capture', 'mlir-typed-class-callback-receiver',
        'mlir-class-delegate-field-capture', 'mlir-class-delegate-field-unchecked')) {
        $source = "tests/$name.ts"
        $directory = Join-Path $scratch $name
        [IO.Directory]::CreateDirectory($directory) | Out-Null
        [IO.Directory]::CreateDirectory((Join-Path $directory 'node')) | Out-Null
        Set-Content -LiteralPath (Join-Path $directory 'node/package.json') -Value '{"type":"commonjs"}' -NoNewline
        Copy-Item 'compiler/bin/Release/net10.0/Tsnet.Runtime.dll' $directory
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
        if ($name -in @('mlir-typed-class-array-callback-optional',
            'mlir-typed-class-optional-callback-identity',
            'mlir-typed-class-callback-local-capture', 'mlir-typed-class-callback-receiver',
            'mlir-class-delegate-field-unchecked')) {
            if (-not $LASTEXITCODE) { throw "An unsupported callback was accepted: $name" }
            continue
        }
        if ($LASTEXITCODE) {
            $reason = [IO.File]::ReadAllText("$directory/rejection.txt").Trim()
            throw "A typed callback was rejected: $name. $reason"
        }
        $ir = [IO.File]::ReadAllText("$directory/typed.mlir")
        if ($ir -cne [IO.File]::ReadAllText("$directory/default.mlir")) {
            throw "Callback modes emitted different IR: $name"
        }
        $direct = $ir.Contains('func.call @function__')
        $delegate = $ir.Contains('"tsnet.clr_delegate_call"')
        if ($name -eq 'mlir-typed-class-delegate-field') {
            if (-not $delegate) { throw 'A mutable callback field did not use typed delegate dispatch' }
        } elseif ($name -eq 'mlir-typed-fixed-class-callback') {
            if (-not $direct -or $delegate) { throw 'A fixed callback did not use a direct call' }
        } elseif ($name -eq 'mlir-typed-class-optional-callback-field') {
            if ($ir.Contains('func.call @__tsnet_call(')) { throw 'An optional typed callback used dynamic call dispatch' }
        } elseif ($direct -or -not $delegate) {
            throw 'Multiple callback targets lost delegate dispatch'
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
