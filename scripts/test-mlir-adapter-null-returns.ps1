$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$tempRoot = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-adapter-null-returns-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempRoot | Out-Null
try {
    $source = Join-Path $repoRoot 'tests/mlir-adapter-null-returns.ts'
    $nodeOutput = Join-Path $tempRoot 'node'
    New-Item -ItemType Directory -Path $nodeOutput | Out-Null
    tsc.cmd $source --strict --target ES2022 --module ES2022 --outDir $nodeOutput
    if ($LASTEXITCODE -ne 0) { throw 'TypeScript compilation failed.' }
    $expected = (& node (Join-Path $nodeOutput 'mlir-adapter-null-returns.js')) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Node execution failed.' }

    $compiler = Join-Path $repoRoot 'compiler/bin/Release/net10.0/tsnetc.dll'
    $strictAssembly = Join-Path $tempRoot 'strict.dll'
    $previousPreference = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $diagnostic = @(& dotnet $compiler --backend mlir --no-dynamic $source $strictAssembly 2>&1)
        $strictExitCode = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $previousPreference }
    if ($strictExitCode -eq 0 -or ($diagnostic -join "`n") -notmatch 'Dynamic code is disabled') {
        throw 'The any callback boundary should be rejected with --no-dynamic.'
    }

    $assembly = Join-Path $tempRoot 'default.dll'
    & dotnet $compiler --backend mlir $source $assembly
    if ($LASTEXITCODE -ne 0) { throw 'Default compilation failed.' }
    Copy-Item (Join-Path $repoRoot 'runtime/bin/Release/net10.0/Tsnet.Runtime.dll') $tempRoot
    $runtimeConfig = Join-Path $tempRoot 'runtimeconfig.json'
    [IO.File]::WriteAllText($runtimeConfig, '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
    $actual = (& dotnet exec --runtimeconfig $runtimeConfig $assembly) -join "`n"
    if ($LASTEXITCODE -ne 0 -or $actual -cne $expected) {
        throw "Output differed from Node.`nNode:`n$expected`nts.net:`n$actual"
    }
    $actual
}
finally {
    $resolvedTemp = [IO.Path]::GetFullPath($tempRoot)
    $resolvedParent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if ($resolvedTemp.StartsWith($resolvedParent, [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $resolvedTemp -Recurse -Force
    }
}
