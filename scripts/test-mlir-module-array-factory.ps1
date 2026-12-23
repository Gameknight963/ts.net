param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if (-not $SkipBuild) {
        dotnet build compiler -c Release --no-restore --nologo -v quiet
        if ($LASTEXITCODE -ne 0) { throw 'Compiler build failed.' }
        dotnet build runtime -c Release --no-restore --nologo -v quiet
        if ($LASTEXITCODE -ne 0) { throw 'Runtime build failed.' }
    }

    $directory = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-module-array-factory-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $directory | Out-Null
    try {
        $source = 'tests/mlir-module-array-factory.ts'
        $strictMlir = Join-Path $directory 'strict.mlir'
        $defaultMlir = Join-Path $directory 'default.mlir'
        $strictAssembly = Join-Path $directory 'strict.dll'
        $defaultAssembly = Join-Path $directory 'default.dll'
        $compiler = 'compiler/bin/Release/net10.0/tsnetc.dll'

        dotnet $compiler --backend mlir --no-dynamic --emit-mlir $strictMlir $source $strictAssembly
        if ($LASTEXITCODE -ne 0) { throw '--no-dynamic rejected the typed module array factory.' }
        dotnet $compiler --backend mlir --emit-mlir $defaultMlir $source $defaultAssembly
        if ($LASTEXITCODE -ne 0) { throw 'Default compilation failed.' }
        if ([IO.File]::ReadAllText($strictMlir) -cne [IO.File]::ReadAllText($defaultMlir)) {
            throw 'Default and --no-dynamic emitted different code.'
        }

        $ir = [IO.File]::ReadAllText($strictMlir)
        if ($ir -notmatch 'func\.func @function__f\d+\(\) -> !tsnet\.int32_array' -or
            $ir -notmatch 'tsnet\.static_read.*-> !tsnet\.int32_array' -or
            $ir -notmatch 'call @__tsnet_read_int32_array\(' -or
            $ir -notmatch 'call @__tsnet_write_int32_array\(') {
            throw 'The captured factory result was not stored and accessed as a typed static Int32Array.'
        }

        $escapeSource = Join-Path $directory 'escaped.ts'
        [IO.File]::WriteAllText($escapeSource, @'
export {};
const table = (() => { const values = new Int32Array(2); values[0] = 7; return values; })();
const escaped: unknown = table;
console.log((escaped as Int32Array)[0]);
'@)
        $previousErrorActionPreference = $ErrorActionPreference
        try {
            $ErrorActionPreference = 'Continue'
            $rejection = @(& dotnet $compiler --backend mlir --no-dynamic $escapeSource `
                (Join-Path $directory 'escaped-strict.dll') 2>&1 | ForEach-Object { $_.ToString() })
            $rejectionExit = $LASTEXITCODE
        }
        finally { $ErrorActionPreference = $previousErrorActionPreference }
        if ($rejectionExit -eq 0) { throw '--no-dynamic accepted an array factory result that escapes as unknown.' }
        $escapeNodeOutput = @(& node --experimental-strip-types $escapeSource 2>&1 | ForEach-Object { $_.ToString() })
        if ($LASTEXITCODE -ne 0) { throw 'Node failed on the escaping array reference.' }

        $asyncSource = Join-Path $directory 'async.ts'
        [IO.File]::WriteAllText($asyncSource, @'
export {};
const table = (async (): Promise<Int32Array> => {
    const values = new Int32Array(2);
    values[0] = 7;
    return values;
})();
table.then(values => console.log(values[0]));
'@)
        $asyncNodeOutput = @(& node --experimental-strip-types $asyncSource 2>&1 | ForEach-Object { $_.ToString() })
        if ($LASTEXITCODE -ne 0) { throw 'Node failed on the async array factory.' }
        try {
            $ErrorActionPreference = 'Continue'
            $asyncRejection = @(& dotnet $compiler --backend mlir --no-dynamic $asyncSource `
                (Join-Path $directory 'async-strict.dll') 2>&1 | ForEach-Object { $_.ToString() })
            $asyncRejectionExit = $LASTEXITCODE
        }
        finally { $ErrorActionPreference = 'Stop' }
        if ($asyncRejectionExit -eq 0) { throw '--no-dynamic treated an async factory result as a synchronous array.' }

        $nodeOutput = @(& node --experimental-strip-types $source 2>&1 | ForEach-Object { $_.ToString() })
        if ($LASTEXITCODE -ne 0) { throw 'Node reference failed.' }

        [IO.File]::WriteAllText((Join-Path $directory 'runtimeconfig.json'),
            '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
        Copy-Item 'runtime/bin/Release/net10.0/Tsnet.Runtime.dll' $directory
        $strictOutput = @(& dotnet exec --runtimeconfig (Join-Path $directory 'runtimeconfig.json') $strictAssembly 2>&1 |
            ForEach-Object { $_.ToString() })
        if ($LASTEXITCODE -ne 0) { throw 'The typed assembly failed at runtime.' }
        $defaultOutput = @(& dotnet exec --runtimeconfig (Join-Path $directory 'runtimeconfig.json') $defaultAssembly 2>&1 |
            ForEach-Object { $_.ToString() })
        if ($LASTEXITCODE -ne 0) { throw 'The default assembly failed at runtime.' }
        if (($strictOutput -join "`n") -cne ($nodeOutput -join "`n") -or
            ($defaultOutput -join "`n") -cne ($nodeOutput -join "`n")) {
            throw 'Node, default, and --no-dynamic output differed.'
        }

        $escapeDefaultAssembly = Join-Path $directory 'escaped-default.dll'
        dotnet $compiler --backend mlir $escapeSource $escapeDefaultAssembly
        if ($LASTEXITCODE -ne 0) { throw 'Default compilation rejected the escaping array reference.' }
        $escapeDefaultOutput = @(& dotnet exec --runtimeconfig (Join-Path $directory 'runtimeconfig.json') `
            $escapeDefaultAssembly 2>&1 | ForEach-Object { $_.ToString() })
        if ($LASTEXITCODE -ne 0 -or ($escapeDefaultOutput -join "`n") -cne ($escapeNodeOutput -join "`n")) {
            throw 'Default compatibility output for the escaping array differed from Node.'
        }

        $asyncDefaultMlir = Join-Path $directory 'async-default.mlir'
        $asyncDefaultAssembly = Join-Path $directory 'async-default.dll'
        dotnet $compiler --backend mlir --emit-mlir $asyncDefaultMlir $asyncSource $asyncDefaultAssembly
        if ($LASTEXITCODE -ne 0) { throw 'Default compilation rejected the async array factory.' }
        if ([IO.File]::ReadAllText($asyncDefaultMlir) -notmatch 'func\.func @function__f\d+\(\) -> !tsnet\.value') {
            throw 'Default compilation gave the async factory a synchronous array return type.'
        }
        $asyncDefaultOutput = @(& dotnet exec --runtimeconfig (Join-Path $directory 'runtimeconfig.json') `
            $asyncDefaultAssembly 2>&1 | ForEach-Object { $_.ToString() })
        if ($LASTEXITCODE -ne 0 -or ($asyncDefaultOutput -join "`n") -cne ($asyncNodeOutput -join "`n")) {
            throw 'Default compatibility output for the async array factory differed from Node.'
        }

        Write-Output 'Direct module array factory: typed parity, init order, and escape checks pass.'
    }
    finally { Remove-Item -LiteralPath $directory -Recurse -Force }
}
finally { Pop-Location }
