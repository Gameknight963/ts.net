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

    $constructorSource = Join-Path $repoRoot 'tests/mlir-closure-constructor-fields.ts'
    $constructorExpected = @(& node --experimental-strip-types $constructorSource 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Node failed to run the constructor closure fixture.' }
    $constructorStrictMlir = Join-Path $tempRoot 'constructor-strict.mlir'
    $constructorDefaultMlir = Join-Path $tempRoot 'constructor-default.mlir'
    $constructorStrictAssembly = Join-Path $tempRoot 'constructor-strict.dll'
    $constructorDefaultAssembly = Join-Path $tempRoot 'constructor-default.dll'
    & dotnet $compiler --backend mlir --no-dynamic --emit-mlir $constructorStrictMlir $constructorSource $constructorStrictAssembly
    if ($LASTEXITCODE -ne 0) { throw 'The constructor closure fixture failed with --no-dynamic.' }
    & dotnet $compiler --backend mlir --emit-mlir $constructorDefaultMlir $constructorSource $constructorDefaultAssembly
    if ($LASTEXITCODE -ne 0) { throw 'The constructor closure fixture failed in default mode.' }
    if ((Get-FileHash $constructorStrictMlir -Algorithm SHA256).Hash -ne
        (Get-FileHash $constructorDefaultMlir -Algorithm SHA256).Hash) {
        throw 'The constructor closure fixture emitted different MLIR with --no-dynamic.'
    }
    $constructorIr = [IO.File]::ReadAllText($constructorStrictMlir)
    if ($constructorIr -match 'call @__tsnet_(?:index_get|call_value|call_argument)\(' -or
        $constructorIr -notmatch 'tsnet\.clr_record_read' -or $constructorIr -notmatch 'tsnet\.clr_record_write' -or
        $constructorIr -notmatch 'func\.call @add_' -or $constructorIr -notmatch 'func\.call @read_') {
        throw 'The constructor closure fixture did not use typed record storage and calls.'
    }
    foreach ($assembly in @($constructorStrictAssembly, $constructorDefaultAssembly)) {
        $actual = @(& dotnet exec --runtimeconfig $runtimeConfig $assembly 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
        if ($LASTEXITCODE -ne 0 -or $actual -ne $constructorExpected) {
            throw "Constructor closure output differed from Node for $assembly."
        }
    }
    Write-Output 'Constructor closure fields: Node output matches; strict/default MLIR is identical and uses typed records.'

    $typedArraySource = Join-Path $repoRoot 'tests/mlir-closure-constructor-typed-array.ts'
    $typedArrayExpected = @(& node --experimental-strip-types $typedArraySource 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Node failed to run the typed array closure fixture.' }
    $typedArrayStrictMlir = Join-Path $tempRoot 'typed-array-strict.mlir'
    $typedArrayDefaultMlir = Join-Path $tempRoot 'typed-array-default.mlir'
    $typedArrayStrictAssembly = Join-Path $tempRoot 'typed-array-strict.dll'
    $typedArrayDefaultAssembly = Join-Path $tempRoot 'typed-array-default.dll'
    & dotnet $compiler --backend mlir --no-dynamic --emit-mlir $typedArrayStrictMlir $typedArraySource $typedArrayStrictAssembly
    if ($LASTEXITCODE -ne 0) { throw 'The typed array closure fixture failed with --no-dynamic.' }
    & dotnet $compiler --backend mlir --emit-mlir $typedArrayDefaultMlir $typedArraySource $typedArrayDefaultAssembly
    if ($LASTEXITCODE -ne 0) { throw 'The typed array closure fixture failed in default mode.' }
    if ((Get-FileHash $typedArrayStrictMlir -Algorithm SHA256).Hash -ne
        (Get-FileHash $typedArrayDefaultMlir -Algorithm SHA256).Hash) {
        throw 'The typed array closure fixture emitted different MLIR with --no-dynamic.'
    }
    $typedArrayIr = [IO.File]::ReadAllText($typedArrayStrictMlir)
    if ($typedArrayIr -match 'call @__tsnet_(?:index_get|call_value|call_argument)\(' -or
        $typedArrayIr -notmatch 'tsnet\.clr_record_read' -or $typedArrayIr -notmatch 'tsnet\.clr_record_write' -or
        $typedArrayIr -notmatch 'func\.call @update_' -or $typedArrayIr -notmatch 'func\.call @finish_' -or
        $typedArrayIr -notmatch '!tsnet\.uint8_array') {
        throw 'The typed array closure fixture did not use typed record storage and calls.'
    }
    foreach ($assembly in @($typedArrayStrictAssembly, $typedArrayDefaultAssembly)) {
        $actual = @(& dotnet exec --runtimeconfig $runtimeConfig $assembly 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
        if ($LASTEXITCODE -ne 0 -or $actual -ne $typedArrayExpected) {
            throw "Typed array closure output differed from Node for $assembly."
        }
    }
    Write-Output 'Typed array closures: Node output matches; strict/default MLIR is identical and uses typed records.'

    $constructorAliasSource = Join-Path $repoRoot 'tests/mlir-closure-constructor-field-alias.ts'
    $constructorAliasExpected = @(& node --experimental-strip-types $constructorAliasSource 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Node failed to run the constructor closure alias fixture.' }
    $previousErrorActionPreference = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $strictOutput = @(& dotnet $compiler --backend mlir --no-dynamic $constructorAliasSource `
            (Join-Path $tempRoot 'constructor-alias-strict.dll') 2>&1 | ForEach-Object { $_.ToString() })
        $strictExitCode = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $previousErrorActionPreference }
    if ($strictExitCode -eq 0 -or ($strictOutput -join "`n") -notmatch 'Dynamic code is disabled') {
        throw 'Aliasing or reassigning a constructor closure field should be rejected with --no-dynamic.'
    }
    $constructorAliasAssembly = Join-Path $tempRoot 'constructor-alias-default.dll'
    & dotnet $compiler --backend mlir $constructorAliasSource $constructorAliasAssembly
    if ($LASTEXITCODE -ne 0) { throw 'The constructor closure alias fixture failed in default mode.' }
    $constructorAliasActual = @(& dotnet exec --runtimeconfig $runtimeConfig $constructorAliasAssembly 2>&1 |
        ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0 -or $constructorAliasActual -ne $constructorAliasExpected) {
        throw 'Constructor closure alias compatibility output differed from Node.'
    }
    Write-Output 'Constructor closure aliases: strict mode rejects them; compatibility output matches Node.'

    $lexicalThisSource = Join-Path $repoRoot 'tests/mlir-closure-constructor-lexical-this.ts'
    $lexicalThisExpected = @(& node --experimental-strip-types $lexicalThisSource 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Node failed to run the lexical this fixture.' }
    $previousErrorActionPreference = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $strictOutput = @(& dotnet $compiler --backend mlir --no-dynamic $lexicalThisSource `
            (Join-Path $tempRoot 'lexical-this-strict.dll') 2>&1 | ForEach-Object { $_.ToString() })
        $strictExitCode = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $previousErrorActionPreference }
    if ($strictExitCode -eq 0 -or ($strictOutput -join "`n") -notmatch 'Dynamic code is disabled') {
        throw 'A closure method using lexical this or arguments should be rejected with --no-dynamic.'
    }
    $lexicalThisAssembly = Join-Path $tempRoot 'lexical-this-default.dll'
    & dotnet $compiler --backend mlir $lexicalThisSource $lexicalThisAssembly
    if ($LASTEXITCODE -ne 0) { throw 'The lexical this fixture failed in default mode.' }
    $lexicalThisActual = @(& dotnet exec --runtimeconfig $runtimeConfig $lexicalThisAssembly 2>&1 |
        ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0 -or $lexicalThisActual -ne $lexicalThisExpected) {
        throw 'Lexical this compatibility output differed from Node.'
    }
    Write-Output 'Closure methods with lexical this/arguments: strict mode rejects them; compatibility matches Node.'

    foreach ($case in @(
        @{ Source = 'tests/mlir-closure-constructor-self-alias.ts'; Name = 'self-alias'; Description = 'Constructor this aliases' },
        @{ Source = 'tests/mlir-closure-constructor-method-alias.ts'; Name = 'method-alias'; Description = 'Closure method aliases and identity' }
    )) {
        $caseSource = Join-Path $repoRoot $case.Source
        $caseExpected = @(& node --experimental-strip-types $caseSource 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
        if ($LASTEXITCODE -ne 0) { throw "Node failed to run the $($case.Name) fixture." }
        $previousErrorActionPreference = $ErrorActionPreference
        try {
            $ErrorActionPreference = 'Continue'
            $strictOutput = @(& dotnet $compiler --backend mlir --no-dynamic $caseSource `
                (Join-Path $tempRoot ($case.Name + '-strict.dll')) 2>&1 | ForEach-Object { $_.ToString() })
            $strictExitCode = $LASTEXITCODE
        }
        finally { $ErrorActionPreference = $previousErrorActionPreference }
        if ($strictExitCode -eq 0 -or ($strictOutput -join "`n") -notmatch 'Dynamic code is disabled') {
            throw "$($case.Description) should be rejected with --no-dynamic."
        }
        $caseAssembly = Join-Path $tempRoot ($case.Name + '-default.dll')
        & dotnet $compiler --backend mlir $caseSource $caseAssembly
        if ($LASTEXITCODE -ne 0) { throw "The $($case.Name) fixture failed in default mode." }
        $caseActual = @(& dotnet exec --runtimeconfig $runtimeConfig $caseAssembly 2>&1 |
            ForEach-Object { $_.ToString() }) -join "`n"
        if ($LASTEXITCODE -ne 0 -or $caseActual -ne $caseExpected) {
            throw "$($case.Description) compatibility output differed from Node."
        }
        Write-Output "$($case.Description): strict mode rejects them; compatibility output matches Node."
    }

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
