param([switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
Push-Location $repoRoot
$directory = $null
try {
    if (-not $SkipBuild) {
        dotnet build compiler -c Release --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Compiler build failed' }
        dotnet build runtime -c Release --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Runtime build failed' }
    }

    $source = 'tests/mlir-typed-class-predicate-field-capture.ts'
    $directory = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-class-predicate-' + [guid]::NewGuid().ToString('N'))
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $nodeDirectory = Join-Path $directory 'node'
    tsc.cmd $source --strict --target ES2022 --module commonjs --outDir $nodeDirectory
    if ($LASTEXITCODE) { throw 'TypeScript compilation failed' }
    $expected = (& node (Join-Path $nodeDirectory 'mlir-typed-class-predicate-field-capture.js')) -join "`n"
    if ($LASTEXITCODE) { throw 'Node execution failed' }

    $compiler = 'compiler/bin/Release/net10.0/tsnetc.dll'
    foreach ($mode in @('typed', 'default')) {
        $arguments = @('--backend', 'mlir', '--emit-mlir', (Join-Path $directory "$mode.mlir"))
        if ($mode -eq 'typed') { $arguments += '--no-dynamic' }
        $arguments += @($source, (Join-Path $directory "$mode.dll"))
        & dotnet $compiler @arguments
        if ($LASTEXITCODE) { throw "$mode compilation failed" }
    }

    $typedMlir = [IO.File]::ReadAllText((Join-Path $directory 'typed.mlir'))
    $defaultMlir = [IO.File]::ReadAllText((Join-Path $directory 'default.mlir'))
    if ($typedMlir -cne $defaultMlir) { throw 'Typed and default modes emitted different MLIR' }
    if ($typedMlir -match 'lexical_frame|make_function' -or $typedMlir -notmatch 'tsnet\.clr_record_read') {
        throw 'Expected inline predicate code with direct typed field reads'
    }

    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
    [IO.File]::WriteAllText((Join-Path $directory 'typed.runtimeconfig.json'),
        '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
    $actual = (& dotnet (Join-Path $directory 'typed.dll')) -join "`n"
    if ($LASTEXITCODE) { throw 'ts.net execution failed' }
    if ($actual -cne $expected) { throw "Output differs from Node`nNode:`n$expected`nts.net:`n$actual" }

    $fallbackSource = 'tests/mlir-class-predicate-getter-fallback.ts'
    $fallbackNode = Join-Path $directory 'fallback-node'
    tsc.cmd $fallbackSource --strict --target ES2022 --module commonjs --outDir $fallbackNode
    if ($LASTEXITCODE) { throw 'Getter fallback TypeScript compilation failed' }
    $fallbackExpected = (& node (Join-Path $fallbackNode 'mlir-class-predicate-getter-fallback.js')) -join "`n"
    if ($LASTEXITCODE) { throw 'Getter fallback Node execution failed' }

    $previous = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $diagnostic = (& dotnet $compiler --backend mlir --no-dynamic $fallbackSource `
            (Join-Path $directory 'fallback-typed.dll') 2>&1) -join "`n"
        $status = $LASTEXITCODE
    } finally { $ErrorActionPreference = $previous }
    if ($status -eq 0 -or $diagnostic -notmatch 'Dynamic code is disabled') {
        throw "The getter callback should remain outside this typed fast path`n$diagnostic"
    }

    & dotnet $compiler --backend mlir --emit-mlir (Join-Path $directory 'fallback.mlir') `
        $fallbackSource (Join-Path $directory 'fallback-default.dll')
    if ($LASTEXITCODE) { throw 'Default getter fallback compilation failed' }
    [IO.File]::WriteAllText((Join-Path $directory 'fallback-default.runtimeconfig.json'),
        '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
    $fallbackActual = (& dotnet (Join-Path $directory 'fallback-default.dll')) -join "`n"
    if ($LASTEXITCODE -or $fallbackActual -cne $fallbackExpected) {
        throw "Getter fallback output differs from Node`nNode:`n$fallbackExpected`nts.net:`n$fallbackActual"
    }
    $actual
} finally {
    if ($directory) {
        $resolved = [IO.Path]::GetFullPath($directory)
        $tempParent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
        if ($resolved.StartsWith($tempParent, [StringComparison]::OrdinalIgnoreCase)) {
            Remove-Item -LiteralPath $resolved -Recurse -Force
        }
    }
    Pop-Location
}
