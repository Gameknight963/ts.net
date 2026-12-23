param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $repoRoot 'compiler/bin/Release/net10.0/tsnetc.dll'
if (-not $SkipBuild) {
    $native = Join-Path $repoRoot 'artifacts/mlir-native/build/Release/tsnet_mlir.dll'
    & dotnet build (Join-Path $repoRoot 'compiler') -c Release --nologo -v quiet -p:UseSharedCompilation=false "-p:TsnetMlirNativeLibrary=$native"
    if ($LASTEXITCODE -ne 0) { throw 'The compiler build failed.' }
    & dotnet build (Join-Path $repoRoot 'runtime') -c Release --nologo -v quiet -p:UseSharedCompilation=false
    if ($LASTEXITCODE -ne 0) { throw 'The runtime build failed.' }
}
if (-not (Test-Path -LiteralPath $compiler)) { throw "Compiler assembly not found: $compiler" }

$tempRoot = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-closure-class-fields-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempRoot | Out-Null
try {
    Copy-Item -LiteralPath (Join-Path $repoRoot 'runtime/bin/Release/net10.0/Tsnet.Runtime.dll') -Destination $tempRoot
    $runtimeConfig = Join-Path $tempRoot 'runtimeconfig.json'
    [IO.File]::WriteAllText($runtimeConfig, '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')

    $source = Join-Path $repoRoot 'tests/mlir-closure-class-fields.ts'
    $expected = @(& node --experimental-strip-types $source 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Node failed to run the closure field fixture.' }

    $strictMlir = Join-Path $tempRoot 'strict.mlir'
    $defaultMlir = Join-Path $tempRoot 'default.mlir'
    $strictAssembly = Join-Path $tempRoot 'strict.dll'
    $defaultAssembly = Join-Path $tempRoot 'default.dll'
    & dotnet $compiler --backend mlir --no-dynamic --emit-mlir $strictMlir $source $strictAssembly
    if ($LASTEXITCODE -ne 0) { throw 'The closure field fixture failed with --no-dynamic.' }
    & dotnet $compiler --backend mlir --emit-mlir $defaultMlir $source $defaultAssembly
    if ($LASTEXITCODE -ne 0) { throw 'The closure field fixture failed in default mode.' }
    if ((Get-FileHash $strictMlir -Algorithm SHA256).Hash -ne (Get-FileHash $defaultMlir -Algorithm SHA256).Hash) {
        throw 'The closure field fixture emitted different MLIR with --no-dynamic.'
    }

    $ir = [IO.File]::ReadAllText($strictMlir)
    if ($ir -match 'call @__tsnet_(?:index_get|call_value|call_argument)\(') {
        throw 'The typed closure field fixture emitted a dynamic property or call helper.'
    }
    foreach ($assembly in @($strictAssembly, $defaultAssembly)) {
        $actual = @(& dotnet exec --runtimeconfig $runtimeConfig $assembly 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
        if ($LASTEXITCODE -ne 0 -or $actual -ne $expected) { throw "Output differed from Node for $assembly." }
    }
    Write-Output 'Closure class fields: Node output matches; strict/default MLIR is identical and has direct typed calls.'

    $reassignmentSource = Join-Path $repoRoot 'tests/mlir-closure-class-field-reassignment.ts'
    $reassignmentExpected = @(& node --experimental-strip-types $reassignmentSource 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Node failed to run the reassignment fixture.' }
    $previousErrorActionPreference = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $strictOutput = @(& dotnet $compiler --backend mlir --no-dynamic $reassignmentSource (Join-Path $tempRoot 'reassignment-strict.dll') 2>&1 |
            ForEach-Object { $_.ToString() })
        $strictExitCode = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $previousErrorActionPreference }
    if ($strictExitCode -eq 0 -or ($strictOutput -join "`n") -notmatch 'Dynamic code is disabled') {
        throw 'The reassigned closure field should be rejected with --no-dynamic.'
    }
    $reassignmentAssembly = Join-Path $tempRoot 'reassignment-default.dll'
    & dotnet $compiler --backend mlir $reassignmentSource $reassignmentAssembly
    if ($LASTEXITCODE -ne 0) { throw 'The reassignment fixture failed in default mode.' }
    $reassignmentActual = @(& dotnet exec --runtimeconfig $runtimeConfig $reassignmentAssembly 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0 -or $reassignmentActual -ne $reassignmentExpected) {
        throw 'Compatibility output differed from Node for the reassignment fixture.'
    }
    Write-Output 'Closure field reassignment: strict mode rejects it; compatibility output matches Node.'
}
finally {
    $tempRootFull = [IO.Path]::GetFullPath($tempRoot)
    $systemTempFull = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
    if ($tempRootFull.StartsWith($systemTempFull, [StringComparison]::OrdinalIgnoreCase) -and
        [IO.Path]::GetFileName($tempRootFull).StartsWith('tsnet-closure-class-fields-', [StringComparison]::Ordinal)) {
        Remove-Item -LiteralPath $tempRootFull -Recurse -Force
    }
}
