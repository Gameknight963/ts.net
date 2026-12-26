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

$tempRoot = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-class-callback-field-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempRoot | Out-Null
try {
    Copy-Item -LiteralPath (Join-Path $repoRoot 'runtime/bin/Release/net10.0/Tsnet.Runtime.dll') -Destination $tempRoot
    $runtimeConfig = Join-Path $tempRoot 'runtimeconfig.json'
    [IO.File]::WriteAllText($runtimeConfig, '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')

    $source = Join-Path $repoRoot 'tests/mlir-class-constructor-callback-field.ts'
    $expected = @(& node --experimental-strip-types $source 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Node failed to run the constructor callback field fixture.' }

    $strictMlir = Join-Path $tempRoot 'strict.mlir'
    $defaultMlir = Join-Path $tempRoot 'default.mlir'
    $strictAssembly = Join-Path $tempRoot 'strict.dll'
    $defaultAssembly = Join-Path $tempRoot 'default.dll'
    & dotnet $compiler --backend mlir --no-dynamic --emit-mlir $strictMlir $source $strictAssembly
    if ($LASTEXITCODE -ne 0) { throw 'The constructor callback field fixture failed with --no-dynamic.' }
    & dotnet $compiler --backend mlir --emit-mlir $defaultMlir $source $defaultAssembly
    if ($LASTEXITCODE -ne 0) { throw 'The constructor callback field fixture failed in default mode.' }
    if ((Get-FileHash -LiteralPath $strictMlir -Algorithm SHA256).Hash -ne
        (Get-FileHash -LiteralPath $defaultMlir -Algorithm SHA256).Hash) {
        throw 'Default and --no-dynamic compilation emitted different MLIR.'
    }

    $ir = [IO.File]::ReadAllText($strictMlir)
    if ($ir -notmatch '!tsnet\.clr_delegate' -or
        $ir -match 'call @__tsnet_(?:resolve_this|property_get|index_get|call_value|call_argument)\(') {
        throw 'The constructor callback field was not emitted as a typed delegate field.'
    }
    foreach ($assembly in @($strictAssembly, $defaultAssembly)) {
        $actual = @(& dotnet exec --runtimeconfig $runtimeConfig $assembly 2>&1 |
            ForEach-Object { $_.ToString() }) -join "`n"
        if ($LASTEXITCODE -ne 0 -or $actual -cne $expected) {
            throw "Output differed from Node for $assembly.`nExpected:`n$expected`nActual:`n$actual"
        }
    }

    $unguardedSource = Join-Path $repoRoot 'tests/mlir-class-unguarded-callback-field.ts'
    $previousErrorActionPreference = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $diagnostic = @(& dotnet $compiler --backend mlir --no-dynamic $unguardedSource `
            (Join-Path $tempRoot 'unguarded-strict.dll') 2>&1 | ForEach-Object { $_.ToString() })
        $strictExitCode = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $previousErrorActionPreference }
    if ($strictExitCode -eq 0 -or ($diagnostic -join "`n") -notmatch 'Dynamic code is disabled') {
        throw 'An unguarded call through an uninitialized callback field must retain the compatibility fallback.'
    }

    $sharedSource = Join-Path $repoRoot 'tests/mlir-class-shared-callback-arity.ts'
    $sharedExpected = @(& node --experimental-strip-types $sharedSource 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Node failed to run the shared callback arity fixture.' }
    $previousErrorActionPreference = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $sharedDiagnostic = @(& dotnet $compiler --backend mlir --no-dynamic $sharedSource `
            (Join-Path $tempRoot 'shared-strict.dll') 2>&1 | ForEach-Object { $_.ToString() })
        $sharedStrictExitCode = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $previousErrorActionPreference }
    if ($sharedStrictExitCode -eq 0 -or ($sharedDiagnostic -join "`n") -notmatch 'Dynamic code is disabled') {
        throw 'A callback target with another direct use must not have its emitted signature widened.'
    }
    $sharedAssembly = Join-Path $tempRoot 'shared-default.dll'
    & dotnet $compiler --backend mlir $sharedSource $sharedAssembly
    if ($LASTEXITCODE -ne 0) { throw 'The shared callback arity fixture failed in default mode.' }
    $sharedActual = @(& dotnet exec --runtimeconfig $runtimeConfig $sharedAssembly 2>&1 |
        ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0 -or $sharedActual -cne $sharedExpected) {
        throw "Shared callback arity output differed from Node.`nExpected:`n$sharedExpected`nActual:`n$sharedActual"
    }

    $constructorSource = Join-Path $repoRoot 'tests/mlir-class-constructor-callback-parameter.ts'
    $constructorExpected = @(& node --experimental-strip-types $constructorSource 2>&1 |
        ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Node failed to run the constructor callback parameter fixture.' }
    $constructorStrictIr = Join-Path $tempRoot 'constructor-parameter.strict.mlir'
    $constructorDefaultIr = Join-Path $tempRoot 'constructor-parameter.default.mlir'
    $constructorStrict = Join-Path $tempRoot 'constructor-parameter.strict.dll'
    $constructorDefault = Join-Path $tempRoot 'constructor-parameter.default.dll'
    & dotnet $compiler --backend mlir --no-dynamic --emit-mlir $constructorStrictIr $constructorSource $constructorStrict
    if ($LASTEXITCODE -ne 0) { throw 'The constructor callback parameter fixture failed with --no-dynamic.' }
    & dotnet $compiler --backend mlir --emit-mlir $constructorDefaultIr $constructorSource $constructorDefault
    if ($LASTEXITCODE -ne 0) { throw 'The constructor callback parameter fixture failed in default mode.' }
    if ((Get-FileHash -LiteralPath $constructorStrictIr -Algorithm SHA256).Hash -ne
        (Get-FileHash -LiteralPath $constructorDefaultIr -Algorithm SHA256).Hash) {
        throw 'Default and --no-dynamic compilation emitted different MLIR for the constructor callback parameter.'
    }
    $constructorIr = [IO.File]::ReadAllText($constructorStrictIr)
    if ($constructorIr -notmatch '!tsnet\.clr_delegate<\(!tsnet\.error, !tsnet\.number\) -> \(\)>' -or
        $constructorIr -match 'call @__tsnet_(?:resolve_this|property_get|call_value|call_argument)\(') {
        throw 'The constructor callback parameter was not emitted through a typed delegate field with the Error ABI.'
    }
    foreach ($assembly in @($constructorStrict, $constructorDefault)) {
        $actual = @(& dotnet exec --runtimeconfig $runtimeConfig $assembly 2>&1 |
            ForEach-Object { $_.ToString() }) -join "`n"
        if ($LASTEXITCODE -ne 0 -or $actual -cne $constructorExpected) {
            throw "Constructor callback parameter output differed from Node for $assembly.`nExpected:`n$constructorExpected`nActual:`n$actual"
        }
    }
    $anyCallbackSource = Join-Path $repoRoot 'tests/mlir-class-error-callback-any.ts'
    $anyCallbackExpected = @(& node --experimental-strip-types $anyCallbackSource 2>&1 |
        ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Node failed to run the broad error callback fixture.' }
    $previousErrorActionPreference = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $anyCallbackDiagnostic = @(& dotnet $compiler --backend mlir --no-dynamic $anyCallbackSource `
            (Join-Path $tempRoot 'any-callback-strict.dll') 2>&1 | ForEach-Object { $_.ToString() })
        $anyCallbackStrictExitCode = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $previousErrorActionPreference }
    if ($anyCallbackStrictExitCode -eq 0 -or
        ($anyCallbackDiagnostic -join "`n") -notmatch 'Dynamic code is disabled') {
        throw 'A broad any callback must retain the compatibility fallback for an Error | null delegate.'
    }
    $anyCallbackDefault = Join-Path $tempRoot 'any-callback-default.dll'
    & dotnet $compiler --backend mlir $anyCallbackSource $anyCallbackDefault
    if ($LASTEXITCODE -ne 0) { throw 'The broad error callback fixture failed in default mode.' }
    $anyCallbackActual = @(& dotnet exec --runtimeconfig $runtimeConfig $anyCallbackDefault 2>&1 |
        ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0 -or $anyCallbackActual -cne $anyCallbackExpected) {
        throw "Broad error callback output differed from Node.`nExpected:`n$anyCallbackExpected`nActual:`n$anyCallbackActual"
    }
    Write-Output 'Constructor callback fields and parameters: typed delegates match Node; broad callbacks retain compatibility fallback.'
}
finally {
    $resolvedTemp = [IO.Path]::GetFullPath($tempRoot)
    $resolvedParent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if ($resolvedTemp.StartsWith($resolvedParent, [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $resolvedTemp -Recurse -Force
    }
}
