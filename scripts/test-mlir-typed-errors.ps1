param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $repoRoot 'compiler/bin/Release/net10.0/tsnetc.dll'
if (-not $SkipBuild) {
    & dotnet build (Join-Path $repoRoot 'compiler') -c Release --no-restore --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw 'Compiler build failed.' }
    & dotnet build (Join-Path $repoRoot 'runtime') -c Release --no-restore --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw 'Runtime build failed.' }
}

$tempRoot = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-typed-errors-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempRoot | Out-Null
try {
    Copy-Item -LiteralPath (Join-Path $repoRoot 'runtime/bin/Release/net10.0/Tsnet.Runtime.dll') -Destination $tempRoot
    $runtimeConfig = Join-Path $tempRoot 'runtimeconfig.json'
    [IO.File]::WriteAllText($runtimeConfig, '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')

    function Get-NodeOutput([string]$name, [string]$source) {
        $nodeDir = Join-Path $tempRoot "$name-node"
        New-Item -ItemType Directory -Path $nodeDir | Out-Null
        [IO.File]::WriteAllText((Join-Path $nodeDir 'package.json'), '{"type":"commonjs"}')
        & tsc.cmd $source --strict --target ES2022 --lib ESNext,DOM --module commonjs --outDir $nodeDir
        if ($LASTEXITCODE -ne 0) { throw "TypeScript compilation failed for $name." }
        $output = @(& node (Join-Path $nodeDir "$name.js") | ForEach-Object { $_.ToString() })
        if ($LASTEXITCODE -ne 0) { throw "Node failed for $name." }
        return ($output -join "`n")
    }

    function Get-TsnetOutput([string]$assembly) {
        $output = @(& dotnet exec --runtimeconfig $runtimeConfig $assembly | ForEach-Object { $_.ToString() })
        if ($LASTEXITCODE -ne 0) { throw "ts.net failed to run $assembly." }
        return ($output -join "`n")
    }

    $typedSource = Join-Path $repoRoot 'tests/mlir-typed-errors.ts'
    $typedExpected = Get-NodeOutput 'mlir-typed-errors' $typedSource
    foreach ($mode in @('strict', 'default')) {
        $mlir = Join-Path $tempRoot "$mode.mlir"
        $assembly = Join-Path $tempRoot "$mode.dll"
        if ($mode -eq 'strict') {
            & dotnet $compiler --backend mlir --no-dynamic --emit-mlir $mlir $typedSource $assembly
        } else {
            & dotnet $compiler --backend mlir --emit-mlir $mlir $typedSource $assembly
        }
        if ($LASTEXITCODE -ne 0) { throw "Typed Error compilation failed in $mode mode." }
        if ((Get-TsnetOutput $assembly) -cne $typedExpected) { throw "Typed Error output differed from Node in $mode mode." }
    }
    if ((Get-FileHash (Join-Path $tempRoot 'strict.mlir')).Hash -ne (Get-FileHash (Join-Path $tempRoot 'default.mlir')).Hash) {
        throw 'Accepted Error code emitted different MLIR with --no-dynamic.'
    }
    $typedMlir = [IO.File]::ReadAllText((Join-Path $tempRoot 'strict.mlir'))
    if ($typedMlir -notmatch '@__tsnet_typed_error\(!tsnet.string, i1, i32\)' -or
        $typedMlir -notmatch '@__tsnet_error_instanceof\(!tsnet.error, i32\)' -or
        $typedMlir -notmatch '@__tsnet_error_name\(!tsnet.error\)') {
        throw 'Expected a tagged typed Error constructor, name read, and instanceof check.'
    }
    Write-Output 'Typed Error kinds: Node parity and paired MLIR match'

    foreach ($name in @('mlir-error-own-name', 'mlir-error-alias', 'mlir-error-mutation')) {
        $source = Join-Path $repoRoot "tests/$name.ts"
        $expected = Get-NodeOutput $name $source
        $assembly = Join-Path $tempRoot "$name.dll"
        & dotnet $compiler --backend mlir $source $assembly
        if ($LASTEXITCODE -ne 0) { throw "Compatibility compilation failed for $name." }
        if ((Get-TsnetOutput $assembly) -cne $expected) { throw "Compatibility output differed from Node for $name." }

        $strictAssembly = Join-Path $tempRoot "$name.strict.dll"
        $savedErrorAction = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        $strictOutput = @(& dotnet $compiler --backend mlir --no-dynamic $source $strictAssembly 2>&1 | ForEach-Object { $_.ToString() })
        $strictExitCode = $LASTEXITCODE
        $ErrorActionPreference = $savedErrorAction
        if ($strictExitCode -eq 0 -or ($strictOutput -join "`n") -notmatch 'Dynamic code is disabled') {
            throw "$name should reject its dynamic Error behavior with --no-dynamic."
        }
        Write-Output "${name}: compatibility matches Node; --no-dynamic rejects"
    }
}
finally {
    $resolvedTemp = [IO.Path]::GetFullPath($tempRoot)
    $resolvedParent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if ($resolvedTemp.StartsWith($resolvedParent, [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $resolvedTemp -Recurse -Force
    }
}
exit 0
