param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $repoRoot 'compiler/bin/Release/net10.0/tsnetc.dll'
$runtime = Join-Path $repoRoot 'runtime/bin/Release/net10.0/Tsnet.Runtime.dll'
$fixture = Join-Path $repoRoot 'tests/mlir-multipart-date.ts'
if (-not $SkipBuild) {
    & dotnet build (Join-Path $repoRoot 'compiler') -c Release --no-restore --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw 'The compiler build failed.' }
    & dotnet build (Join-Path $repoRoot 'runtime') -c Release --no-restore --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw 'The runtime build failed.' }
}
if (-not (Test-Path -LiteralPath $compiler)) { throw "Compiler assembly not found: $compiler" }
if (-not (Test-Path -LiteralPath $runtime)) { throw "Runtime assembly not found: $runtime" }

$tempRoot = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-multipart-date-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempRoot | Out-Null
try {
    Copy-Item -LiteralPath $runtime -Destination $tempRoot
    $runtimeConfig = Join-Path $tempRoot 'runtimeconfig.json'
    [IO.File]::WriteAllText($runtimeConfig, '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
    $strictMlir = Join-Path $tempRoot 'strict.mlir'
    $defaultMlir = Join-Path $tempRoot 'default.mlir'
    $strictAssembly = Join-Path $tempRoot 'strict.dll'
    $defaultAssembly = Join-Path $tempRoot 'default.dll'

    & dotnet $compiler --backend mlir --no-dynamic --emit-mlir $strictMlir $fixture $strictAssembly
    if ($LASTEXITCODE -ne 0) { throw 'The multipart Date fixture was rejected with --no-dynamic.' }
    & dotnet $compiler --backend mlir --emit-mlir $defaultMlir $fixture $defaultAssembly
    if ($LASTEXITCODE -ne 0) { throw 'The multipart Date fixture failed in default mode.' }
    if ((Get-FileHash -LiteralPath $strictMlir -Algorithm SHA256).Hash -ne
        (Get-FileHash -LiteralPath $defaultMlir -Algorithm SHA256).Hash) {
        throw '--no-dynamic emitted different MLIR.'
    }
    $generated = Get-Content -LiteralPath $strictMlir -Raw
    if ($generated -notmatch '__tsnet_date_from_numeric_parts' -or
        $generated -notmatch '__tsnet_local_date_field' -or
        $generated -match 'func\.call @__tsnet_builtin\(' -or
        $generated -match 'func\.call @__tsnet_call_arguments_new\(') {
        throw 'The fixture did not use typed Date construction and getters.'
    }

    $nodeLines = @(& node --experimental-strip-types $fixture 2>&1 | ForEach-Object { $_.ToString() })
    if ($LASTEXITCODE -ne 0) { throw 'Node failed to run the fixture.' }
    $strictLines = @(& dotnet exec --runtimeconfig $runtimeConfig $strictAssembly 2>&1 | ForEach-Object { $_.ToString() })
    if ($LASTEXITCODE -ne 0) { throw 'The --no-dynamic assembly failed to run.' }
    $defaultLines = @(& dotnet exec --runtimeconfig $runtimeConfig $defaultAssembly 2>&1 | ForEach-Object { $_.ToString() })
    if ($LASTEXITCODE -ne 0) { throw 'The default assembly failed to run.' }
    $expected = $nodeLines -join "`n"
    if (($strictLines -join "`n") -ne $expected -or ($defaultLines -join "`n") -ne $expected) {
        throw 'Output differed between Node, --no-dynamic, and default mode.'
    }

    $mutationFixture = Join-Path $repoRoot 'tests/mlir-multipart-date-mutation.ts'
    $mutationStrict = Join-Path $tempRoot 'mutation-strict.dll'
    $priorErrorAction = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    & dotnet $compiler --backend mlir --no-dynamic $mutationFixture $mutationStrict *> $null
    $mutationStrictExitCode = $LASTEXITCODE
    $ErrorActionPreference = $priorErrorAction
    if ($mutationStrictExitCode -eq 0) { throw 'A mutated Date was accepted with --no-dynamic.' }
    $mutationDefault = Join-Path $tempRoot 'mutation-default.dll'
    & dotnet $compiler --backend mlir $mutationFixture $mutationDefault
    if ($LASTEXITCODE -ne 0) { throw 'The mutated Date failed in default mode.' }
    $mutationNode = @(& node --experimental-strip-types $mutationFixture 2>&1 | ForEach-Object { $_.ToString() })
    if ($LASTEXITCODE -ne 0) { throw 'Node failed to run the mutated Date fixture.' }
    $mutationNet = @(& dotnet exec --runtimeconfig $runtimeConfig $mutationDefault 2>&1 | ForEach-Object { $_.ToString() })
    if ($LASTEXITCODE -ne 0 -or ($mutationNet -join "`n") -ne ($mutationNode -join "`n")) {
        throw 'Default-mode mutation behavior differed from Node.'
    }
    Write-Output 'Multipart Date construction: Node output and paired MLIR match'
    Write-Output 'Mutable Date: compatibility mode matches Node; --no-dynamic rejects it'
}
finally {
    $resolvedTemp = [IO.Path]::GetFullPath($tempRoot)
    $resolvedParent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if ($resolvedTemp.StartsWith($resolvedParent, [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $resolvedTemp -Recurse -Force
    }
}
