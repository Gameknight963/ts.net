param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.dll'
$runtime = Join-Path $root 'runtime/bin/Release/net10.0/Tsnet.Runtime.dll'
$source = Join-Path $root 'tests/mlir-typed-default-record-array.ts'
$tempRoot = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-default-record-array-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempRoot | Out-Null
try {
    if (-not $SkipBuild) {
        & dotnet build (Join-Path $root 'compiler') -c Release --no-restore --nologo -v quiet
        if ($LASTEXITCODE -ne 0) { throw 'Compiler build failed.' }
        & dotnet build (Join-Path $root 'runtime') -c Release --no-restore --nologo -v quiet
        if ($LASTEXITCODE -ne 0) { throw 'Runtime build failed.' }
    }

    $nodeDirectory = Join-Path $tempRoot 'node'
    New-Item -ItemType Directory -Path $nodeDirectory | Out-Null
    & tsc $source --strict --target ES2022 --module commonjs --outDir $nodeDirectory
    if ($LASTEXITCODE -ne 0) { throw 'TypeScript compilation failed.' }
    $nodeOutput = @(& node (Join-Path $nodeDirectory 'mlir-typed-default-record-array.js') 2>&1 | ForEach-Object { $_.ToString() })
    if ($LASTEXITCODE -ne 0) { throw 'Node execution failed.' }

    Copy-Item -LiteralPath $runtime -Destination $tempRoot
    $runtimeConfig = Join-Path $tempRoot 'runtimeconfig.json'
    [IO.File]::WriteAllText($runtimeConfig, '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
    foreach ($mode in @('typed', 'default')) {
        $arguments = @('--backend', 'mlir', '--emit-mlir', (Join-Path $tempRoot "$mode.mlir"))
        if ($mode -eq 'typed') { $arguments += '--no-dynamic' }
        $arguments += @($source, (Join-Path $tempRoot "$mode.dll"))
        & dotnet $compiler @arguments
        if ($LASTEXITCODE -ne 0) { throw "$mode compilation failed." }
        $actual = @(& dotnet exec --runtimeconfig $runtimeConfig (Join-Path $tempRoot "$mode.dll") 2>&1 | ForEach-Object { $_.ToString() })
        if ($LASTEXITCODE -ne 0) { throw "$mode assembly failed." }
        if (($actual -join "`n") -cne ($nodeOutput -join "`n")) { throw "$mode output differed from Node." }
    }
    if ((Get-FileHash (Join-Path $tempRoot 'typed.mlir')).Hash -ne
        (Get-FileHash (Join-Path $tempRoot 'default.mlir')).Hash) {
        throw '--no-dynamic and default mode emitted different code.'
    }
    $function = [regex]::Match([IO.File]::ReadAllText((Join-Path $tempRoot 'typed.mlir')),
        '(?ms)^  func\.func (?:private )?@create_f\d+\(.*?^  \}').Value
    if (!$function -or $function -notmatch '!tsnet\.clr_record_list<' -or
        $function -match 'tsnet\.make_function|func\.call @__tsnet_(call_function|property_get)') {
        throw 'The defaulted record array did not use typed list storage.'
    }
    Write-Output "Typed default record array matches Node: $($nodeOutput -join ', ')"
}
finally {
    $resolvedTemp = [IO.Path]::GetFullPath($tempRoot)
    $resolvedParent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if ($resolvedTemp.StartsWith($resolvedParent, [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $resolvedTemp -Recurse -Force
    }
}
