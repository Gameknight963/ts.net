param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.dll'
$runtime = Join-Path $root 'runtime/bin/Release/net10.0/Tsnet.Runtime.dll'
$temp = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-record-update-closure-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp | Out-Null
try {
    if (-not $SkipBuild) {
        dotnet build (Join-Path $root 'compiler') -c Release --no-restore --nologo -v quiet
        if ($LASTEXITCODE -ne 0) { throw 'The compiler build failed.' }
        dotnet build (Join-Path $root 'runtime') -c Release --no-restore --nologo -v quiet
        if ($LASTEXITCODE -ne 0) { throw 'The runtime build failed.' }
    }
    if (-not (Test-Path -LiteralPath $compiler) -or -not (Test-Path -LiteralPath $runtime)) {
        throw 'Build the compiler and runtime before running this check.'
    }

    Copy-Item -LiteralPath $runtime -Destination $temp
    $runtimeConfig = Join-Path $temp 'runtimeconfig.json'
    [IO.File]::WriteAllText($runtimeConfig, '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
    $nodeOutput = Join-Path $temp 'node'
    New-Item -ItemType Directory -Path $nodeOutput | Out-Null

    $name = 'mlir-returned-record-update-closure'
    $source = Join-Path $root "tests/$name.ts"
    $project = Join-Path $root "tests/$name.tsconfig.json"
    $expected = $null
    tsc --project $project --noEmit false --outDir $nodeOutput
    if ($LASTEXITCODE -ne 0) { throw 'TypeScript failed to prepare the Node reference.' }
    $expected = @(& node (Join-Path $nodeOutput "$name.js") 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Node failed to run the mutable record closure case.' }

    $strictMlir = Join-Path $temp 'strict.mlir'
    $defaultMlir = Join-Path $temp 'default.mlir'
    $strictAssembly = Join-Path $temp 'strict.dll'
    $defaultAssembly = Join-Path $temp 'default.dll'
    & dotnet $compiler --backend mlir --project $project --no-dynamic --emit-mlir $strictMlir $source $strictAssembly
    if ($LASTEXITCODE -ne 0) { throw 'The mutable record closure was rejected with --no-dynamic.' }
    & dotnet $compiler --backend mlir --project $project --emit-mlir $defaultMlir $source $defaultAssembly
    if ($LASTEXITCODE -ne 0) { throw 'The mutable record closure failed in default mode.' }
    if ((Get-FileHash -LiteralPath $strictMlir -Algorithm SHA256).Hash -ne
        (Get-FileHash -LiteralPath $defaultMlir -Algorithm SHA256).Hash) {
        throw 'The mutable record closure emitted different MLIR with --no-dynamic.'
    }

    $ir = [IO.File]::ReadAllText($strictMlir)
    $typedFunctions = [regex]::Matches($ir, '(?m)^  func.func private @function__f\d+\(%capture: !tsnet\.clr_record<.*\) -> !tsnet\.number \{')
    if ($typedFunctions.Count -lt 5) { throw 'The mutable closures did not receive typed record references.' }
    $readWriteFunctions = 0
    foreach ($match in $typedFunctions) {
        $end = $ir.IndexOf("`n  }", $match.Index)
        if ($end -lt 0) { throw 'A typed record closure has no end marker.' }
        $body = $ir.Substring($match.Index, $end - $match.Index)
        if ($body -notmatch 'tsnet\.clr_record_write' -or
            $body -match '__tsnet_frame_read_slot|__tsnet_index_set_number|tsnet\.record_number_read') {
            throw 'A mutable record closure still uses lexical frames or dynamic property access.'
        }
        if ($body -match 'tsnet\.clr_record_read') { $readWriteFunctions++ }
    }
    if ($readWriteFunctions -lt 4) { throw 'Numeric updates did not read and write captured fields directly.' }
    foreach ($assembly in @($strictAssembly, $defaultAssembly)) {
        $actual = @(& dotnet exec --runtimeconfig $runtimeConfig $assembly 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
        if ($LASTEXITCODE -ne 0 -or $actual -ne $expected) { throw 'A mutable record closure result differed from Node.' }
    }

    $identityName = 'mlir-returned-record-update-closure-identity'
    $identitySource = Join-Path $root "tests/$identityName.ts"
    $identityProject = Join-Path $root "tests/$identityName.tsconfig.json"
    tsc --project $identityProject --noEmit false --outDir $nodeOutput
    if ($LASTEXITCODE -ne 0) { throw 'TypeScript failed to prepare the closure identity reference.' }
    $identityExpected = @(& node (Join-Path $nodeOutput "$identityName.js") 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Node failed to run the closure identity case.' }

    $previousErrorActionPreference = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $strictIdentity = @(& dotnet $compiler --backend mlir --project $identityProject --no-dynamic $identitySource (Join-Path $temp 'identity.strict.dll') 2>&1 | ForEach-Object { $_.ToString() })
        $strictIdentityExitCode = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $previousErrorActionPreference }
    if ($strictIdentityExitCode -eq 0) { throw 'Closure identity observation unexpectedly passed with --no-dynamic.' }

    $identityAssembly = Join-Path $temp 'identity.default.dll'
    & dotnet $compiler --backend mlir --project $identityProject $identitySource $identityAssembly
    if ($LASTEXITCODE -ne 0) { throw 'The closure identity case failed in compatibility mode.' }
    $identityActual = @(& dotnet exec --runtimeconfig $runtimeConfig $identityAssembly 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0 -or $identityActual -ne $identityExpected) {
        throw 'Compatibility mode changed closure identity behavior.'
    }

    $dynamicName = 'mlir-returned-record-update-closure-dynamic'
    $dynamicSource = Join-Path $root "tests/$dynamicName.ts"
    $dynamicProject = Join-Path $root "tests/$dynamicName.tsconfig.json"
    tsc --project $dynamicProject --noEmit false --outDir $nodeOutput
    if ($LASTEXITCODE -ne 0) { throw 'TypeScript failed to prepare the dynamic property reference.' }
    $dynamicExpected = @(& node (Join-Path $nodeOutput "$dynamicName.js") 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Node failed to run the dynamic property reference.' }
    $previousErrorActionPreference = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $dynamicStrict = @(& dotnet $compiler --backend mlir --project $dynamicProject --no-dynamic $dynamicSource (Join-Path $temp 'dynamic.strict.dll') 2>&1 | ForEach-Object { $_.ToString() })
        $dynamicStrictExitCode = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $previousErrorActionPreference }
    if ($dynamicStrictExitCode -eq 0 -or ($dynamicStrict -join "`n") -notmatch 'runtime lexical frame') {
        throw 'A dynamic property write did not remain on the compatibility path.'
    }
    $dynamicAssembly = Join-Path $temp 'dynamic.default.dll'
    & dotnet $compiler --backend mlir --project $dynamicProject $dynamicSource $dynamicAssembly
    if ($LASTEXITCODE -ne 0) { throw 'The dynamic property case failed in compatibility mode.' }
    $dynamicActual = @(& dotnet exec --runtimeconfig $runtimeConfig $dynamicAssembly 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0 -or $dynamicActual -ne $dynamicExpected) {
        throw 'Compatibility mode changed dynamic property behavior.'
    }

    Write-Output "Typed mutable record closures match Node: $expected"
    Write-Output "Closure identity remains on the compatibility path: $identityExpected"
    Write-Output "Dynamic property writes remain compatible: $dynamicExpected"
}
finally {
    $resolvedTemp = [IO.Path]::GetFullPath($temp)
    $resolvedParent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if ($resolvedTemp.StartsWith($resolvedParent, [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $resolvedTemp -Recurse -Force
    }
}
