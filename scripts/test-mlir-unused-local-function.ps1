$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $repoRoot 'compiler/bin/Release/net10.0/tsnetc.dll'
$runtime = Join-Path $repoRoot 'runtime/bin/Release/net10.0/Tsnet.Runtime.dll'
$tempRoot = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-unused-local-function-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempRoot | Out-Null
try {
    & dotnet build (Join-Path $repoRoot 'compiler') -c Release --no-restore --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw 'The compiler build failed.' }
    & dotnet build (Join-Path $repoRoot 'runtime') -c Release --no-restore --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw 'The runtime build failed.' }

    Copy-Item -LiteralPath $runtime -Destination $tempRoot
    $runtimeConfig = Join-Path $tempRoot 'runtimeconfig.json'
    [IO.File]::WriteAllText($runtimeConfig, '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')

    $source = Join-Path $repoRoot 'tests/mlir-unused-local-function.ts'
    $strictMlir = Join-Path $tempRoot 'unused.strict.mlir'
    $defaultMlir = Join-Path $tempRoot 'unused.default.mlir'
    $strictAssembly = Join-Path $tempRoot 'unused.strict.dll'
    $defaultAssembly = Join-Path $tempRoot 'unused.default.dll'
    & dotnet $compiler --backend mlir --no-dynamic --emit-mlir $strictMlir $source $strictAssembly
    if ($LASTEXITCODE -ne 0) { throw 'The unused local function was rejected in --no-dynamic mode.' }
    & dotnet $compiler --backend mlir --emit-mlir $defaultMlir $source $defaultAssembly
    if ($LASTEXITCODE -ne 0) { throw 'The unused local function failed in default mode.' }
    if ((Get-FileHash -LiteralPath $strictMlir -Algorithm SHA256).Hash -ne
        (Get-FileHash -LiteralPath $defaultMlir -Algorithm SHA256).Hash) {
        throw 'Default and --no-dynamic emitted different MLIR for the unused local function.'
    }
    if ((Get-Content -LiteralPath $strictMlir -Raw) -match 'func\.call @__tsnet_frame_') {
        throw 'The unused local function still caused lexical-frame calls to be emitted.'
    }

    $nodeDir = Join-Path $tempRoot 'node'
    New-Item -ItemType Directory -Path $nodeDir | Out-Null
    & tsc --target ES2022 --module commonjs --strict --outDir $nodeDir $source
    if ($LASTEXITCODE -ne 0) { throw 'TypeScript failed to compile the Node reference.' }
    $nodeOutput = @(& node (Join-Path $nodeDir 'mlir-unused-local-function.js') 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Node failed to run the unused local function case.' }
    foreach ($assembly in @($strictAssembly, $defaultAssembly)) {
        $output = @(& dotnet exec --runtimeconfig $runtimeConfig $assembly 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
        if ($LASTEXITCODE -ne 0) { throw "Assembly failed to run: $assembly" }
        if ($output -ne $nodeOutput) { throw 'Node and ts.net outputs differed for the unused local function.' }
    }

    $usedSource = Join-Path $repoRoot 'tests/mlir-used-local-function.ts'
    $previousErrorActionPreference = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $strictErrors = @(& dotnet $compiler --backend mlir --no-dynamic $usedSource (Join-Path $tempRoot 'used.strict.dll') 2>&1 | ForEach-Object { $_.ToString() })
        $strictExitCode = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $previousErrorActionPreference }
    if ($strictExitCode -eq 0) { throw 'The used dynamic local function unexpectedly passed --no-dynamic.' }
    if (($strictErrors -join "`n") -notmatch 'lexical frame') { throw 'The used dynamic local function was rejected for an unexpected reason.' }

    $usedAssembly = Join-Path $tempRoot 'used.default.dll'
    & dotnet $compiler --backend mlir $usedSource $usedAssembly
    if ($LASTEXITCODE -ne 0) { throw 'The used local function failed in default mode.' }
    $usedNodeDir = Join-Path $tempRoot 'node-used'
    New-Item -ItemType Directory -Path $usedNodeDir | Out-Null
    & tsc --target ES2022 --module commonjs --strict --outDir $usedNodeDir $usedSource
    if ($LASTEXITCODE -ne 0) { throw 'TypeScript failed to compile the used local function reference.' }
    $usedNodeOutput = @(& node (Join-Path $usedNodeDir 'mlir-used-local-function.js') 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Node failed to run the used local function reference.' }
    $usedOutput = @(& dotnet exec --runtimeconfig $runtimeConfig $usedAssembly 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0 -or $usedOutput -ne $usedNodeOutput) { throw 'The default compatibility path differed from Node for the used local function.' }

    Write-Output 'Unused local functions are erased in both modes; referenced dynamic captures still use compatibility mode.'
}
finally {
    $resolvedTemp = [IO.Path]::GetFullPath($tempRoot)
    $resolvedParent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if ($resolvedTemp.StartsWith($resolvedParent, [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $resolvedTemp -Recurse -Force
    }
}
