param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.dll'
$runtime = Join-Path $root 'runtime/bin/Release/net10.0/Tsnet.Runtime.dll'
$temp = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-record-method-closure-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp | Out-Null
try {
    if (-not $SkipBuild) {
        dotnet build (Join-Path $root 'compiler') -c Release --no-restore --nologo -v quiet
        if ($LASTEXITCODE -ne 0) { throw 'The compiler build failed.' }
    }
    if (-not (Test-Path -LiteralPath $compiler) -or -not (Test-Path -LiteralPath $runtime)) {
        throw 'Build the compiler and runtime before running this check.'
    }
    Copy-Item -LiteralPath $runtime -Destination $temp
    $runtimeConfig = Join-Path $temp 'runtimeconfig.json'
    [IO.File]::WriteAllText($runtimeConfig, '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
    $nodeOutput = Join-Path $temp 'node'
    New-Item -ItemType Directory -Path $nodeOutput | Out-Null

    $name = 'mlir-returned-record-method-closure'
    $source = Join-Path $root "tests/$name.ts"
    $project = Join-Path $root "tests/$name.tsconfig.json"
    $strictMlir = Join-Path $temp 'strict.mlir'
    $defaultMlir = Join-Path $temp 'default.mlir'
    $strictAssembly = Join-Path $temp 'strict.dll'
    $defaultAssembly = Join-Path $temp 'default.dll'

    tsc --project $project --noEmit false --outDir $nodeOutput
    if ($LASTEXITCODE -ne 0) { throw 'TypeScript failed to prepare the Node reference.' }
    $expected = @(& node (Join-Path $nodeOutput "$name.js") 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Node failed to run the typed closure case.' }

    & dotnet $compiler --backend mlir --project $project --no-dynamic --emit-mlir $strictMlir $source $strictAssembly
    if ($LASTEXITCODE -ne 0) { throw 'The typed closure case was rejected with --no-dynamic.' }
    & dotnet $compiler --backend mlir --project $project --emit-mlir $defaultMlir $source $defaultAssembly
    if ($LASTEXITCODE -ne 0) { throw 'The typed closure case failed in default mode.' }
    if ((Get-FileHash -LiteralPath $strictMlir -Algorithm SHA256).Hash -ne
        (Get-FileHash -LiteralPath $defaultMlir -Algorithm SHA256).Hash) {
        throw 'The typed closure case emitted different MLIR with --no-dynamic.'
    }
    $ir = [IO.File]::ReadAllText($strictMlir)
    $closureBody = [regex]::Match($ir, '(?ms)^  func.func private @function__f\d+\(.*?^  \}').Value
    if (-not $closureBody -or $closureBody.Contains('__tsnet_frame_read_slot') -or
        $closureBody -notmatch 'func.call @next_f\d+' -or $closureBody -notmatch 'func.call @getPosition_f\d+') {
        throw 'The returned closure did not call its captured record methods directly.'
    }
    foreach ($assembly in @($strictAssembly, $defaultAssembly)) {
        $actual = @(& dotnet exec --runtimeconfig $runtimeConfig $assembly 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
        if ($LASTEXITCODE -ne 0 -or $actual -ne $expected) { throw 'A compiled typed closure result differed from Node.' }
    }

    $identityName = 'mlir-returned-record-method-closure-identity'
    $identitySource = Join-Path $root "tests/$identityName.ts"
    $identityProject = Join-Path $root "tests/$identityName.tsconfig.json"
    $previousErrorActionPreference = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $strictOutput = @(& dotnet $compiler --backend mlir --project $identityProject --no-dynamic $identitySource (Join-Path $temp 'identity.strict.dll') 2>&1 | ForEach-Object { $_.ToString() })
        $strictExitCode = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $previousErrorActionPreference }
    if ($strictExitCode -eq 0) { throw 'Closure identity observation unexpectedly passed with --no-dynamic.' }
    & dotnet $compiler --backend mlir --project $identityProject $identitySource (Join-Path $temp 'identity.default.dll')
    if ($LASTEXITCODE -ne 0) { throw 'The closure identity case failed in compatibility mode.' }
    tsc --project $identityProject --noEmit false --outDir $nodeOutput
    if ($LASTEXITCODE -ne 0) { throw 'TypeScript failed to prepare the closure identity reference.' }
    $identityExpected = @(& node (Join-Path $nodeOutput "$identityName.js") 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Node failed to run the closure identity case.' }
    $identityActual = @(& dotnet exec --runtimeconfig $runtimeConfig (Join-Path $temp 'identity.default.dll') 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0 -or $identityActual -ne $identityExpected) {
        throw 'Compatibility mode changed the closure identity case.'
    }

    Write-Output "Typed returned-record method closure matches Node: $expected"
    Write-Output "Closure identity comparison remains on the compatibility path: $identityExpected"
}
finally {
    $resolvedTemp = [IO.Path]::GetFullPath($temp)
    $resolvedParent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if ($resolvedTemp.StartsWith($resolvedParent, [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $resolvedTemp -Recurse -Force
    }
}
