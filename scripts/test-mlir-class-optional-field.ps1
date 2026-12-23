param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $repoRoot 'compiler/bin/Release/net10.0/tsnetc.dll'
if (-not $SkipBuild) {
    & dotnet build (Join-Path $repoRoot 'compiler') -c Release --no-restore --nologo -v quiet -p:UseSharedCompilation=false
    if ($LASTEXITCODE -ne 0) { throw 'The compiler build failed.' }
    & dotnet build (Join-Path $repoRoot 'runtime') -c Release --no-restore --nologo -v quiet -p:UseSharedCompilation=false
    if ($LASTEXITCODE -ne 0) { throw 'The runtime build failed.' }
}
if (-not (Test-Path -LiteralPath $compiler)) { throw "Compiler assembly not found: $compiler" }

$tempRoot = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-class-optional-field-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempRoot | Out-Null
try {
    Copy-Item -LiteralPath (Join-Path $repoRoot 'runtime/bin/Release/net10.0/Tsnet.Runtime.dll') -Destination $tempRoot
    $runtimeConfig = Join-Path $tempRoot 'runtimeconfig.json'
    [IO.File]::WriteAllText($runtimeConfig, '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')

    $source = Join-Path $repoRoot 'tests/mlir-class-optional-field.ts'
    $expected = @(& node --experimental-strip-types $source 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Node failed to run the optional class field fixture.' }

    $strictMlir = Join-Path $tempRoot 'strict.mlir'
    $defaultMlir = Join-Path $tempRoot 'default.mlir'
    $strictAssembly = Join-Path $tempRoot 'strict.dll'
    $defaultAssembly = Join-Path $tempRoot 'default.dll'
    & dotnet $compiler --backend mlir --no-dynamic --emit-mlir $strictMlir $source $strictAssembly
    if ($LASTEXITCODE -ne 0) { throw 'The optional class field fixture failed with --no-dynamic.' }
    & dotnet $compiler --backend mlir --emit-mlir $defaultMlir $source $defaultAssembly
    if ($LASTEXITCODE -ne 0) { throw 'The optional class field fixture failed in default mode.' }
    if ((Get-FileHash -LiteralPath $strictMlir -Algorithm SHA256).Hash -ne
        (Get-FileHash -LiteralPath $defaultMlir -Algorithm SHA256).Hash) {
        throw 'Default and --no-dynamic compilation emitted different MLIR.'
    }

    $ir = [IO.File]::ReadAllText($strictMlir)
    if ($ir -notmatch '!tsnet\.optional_string' -or
        $ir -notmatch '"tsnet\.clr_record_read"' -or $ir -notmatch '"tsnet\.clr_record_write"' -or
        $ir -match 'call @__tsnet_(?:resolve_this|property_get|index_get|call_value|call_argument)\(') {
        throw 'The optional class field or captured counter was not emitted through typed fields and calls.'
    }
    foreach ($assembly in @($strictAssembly, $defaultAssembly)) {
        $actual = @(& dotnet exec --runtimeconfig $runtimeConfig $assembly 2>&1 |
            ForEach-Object { $_.ToString() }) -join "`n"
        if ($LASTEXITCODE -ne 0 -or $actual -cne $expected) {
            throw "Output differed from Node for $assembly.`nExpected:`n$expected`nActual:`n$actual"
        }
    }
    Write-Output 'Optional class fields: typed reads and writes match Node; strict/default MLIR is identical.'

    $nullSource = Join-Path $repoRoot 'tests/mlir-class-optional-field-null.ts'
    $nullExpected = @(& node --experimental-strip-types $nullSource 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Node failed to run the null-valued optional field fixture.' }
    $previousErrorActionPreference = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $diagnostic = @(& dotnet $compiler --backend mlir --no-dynamic $nullSource `
            (Join-Path $tempRoot 'null-strict.dll') 2>&1 | ForEach-Object { $_.ToString() })
        $strictExitCode = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $previousErrorActionPreference }
    if ($strictExitCode -eq 0 -or ($diagnostic -join "`n") -notmatch 'Dynamic code is disabled') {
        throw 'A null write to an optional string field must retain the compatibility fallback.'
    }
    $nullAssembly = Join-Path $tempRoot 'null-default.dll'
    & dotnet $compiler --backend mlir $nullSource $nullAssembly
    if ($LASTEXITCODE -ne 0) { throw 'The null-valued optional field fixture failed in default mode.' }
    $nullActual = @(& dotnet exec --runtimeconfig $runtimeConfig $nullAssembly 2>&1 |
        ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0 -or $nullActual -cne $nullExpected) {
        throw "Null fallback output differed from Node.`nExpected:`n$nullExpected`nActual:`n$nullActual"
    }
    Write-Output 'Null-valued optional fields: --no-dynamic rejects the unsupported representation; compatibility matches Node.'
}
finally {
    $resolvedTemp = [IO.Path]::GetFullPath($tempRoot)
    $resolvedParent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if ($resolvedTemp.StartsWith($resolvedParent, [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $resolvedTemp -Recurse -Force
    }
}
