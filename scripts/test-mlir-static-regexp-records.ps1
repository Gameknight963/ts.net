param([switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
$directory = $null
try {
    if (-not $SkipBuild) {
        dotnet build compiler -c Release --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Compiler build failed' }
        dotnet build runtime -c Release --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Runtime build failed' }
    }

    $directory = Join-Path $env:TEMP ('tsnet-static-regexp-records-' + [guid]::NewGuid().ToString('N'))
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $runtimeConfig = '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}'
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force

    $positive = 'tests/mlir-typed-mixed-string-record-rows.ts'
    $nodeDirectory = Join-Path $directory 'node'
    tsc.cmd $positive --strict --target ES2022 --module commonjs --outDir $nodeDirectory
    if ($LASTEXITCODE) { throw 'Node reference compilation failed' }
    [IO.File]::WriteAllText((Join-Path $nodeDirectory 'package.json'), '{"type":"commonjs"}')
    $expected = (& node (Join-Path $nodeDirectory 'mlir-typed-mixed-string-record-rows.js')) -join "`n"
    if ($LASTEXITCODE) { throw 'Node reference execution failed' }

    foreach ($mode in @('typed', 'default')) {
        $arguments = @('--backend', 'mlir', '--emit-mlir', (Join-Path $directory "$mode.mlir"))
        if ($mode -eq 'typed') { $arguments += '--no-dynamic' }
        $arguments += @($positive, (Join-Path $directory "$mode.dll"))
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll @arguments
        if ($LASTEXITCODE) { throw "$mode compilation failed" }
    }
    if ([IO.File]::ReadAllText((Join-Path $directory 'typed.mlir')) -cne
        [IO.File]::ReadAllText((Join-Path $directory 'default.mlir'))) {
        throw 'Typed and default modes emitted different code'
    }
    $mlir = [IO.File]::ReadAllText((Join-Path $directory 'typed.mlir'))
    if ($mlir -notmatch 'func\.call @__tsnet_regexp_test\(' -or
        $mlir -match 'func\.call @__tsnet_(get_property|method_|call_|frame_)') {
        throw 'Expected a direct typed regex call without dynamic calls'
    }
    [IO.File]::WriteAllText((Join-Path $directory 'typed.runtimeconfig.json'), $runtimeConfig)
    $actual = (& dotnet (Join-Path $directory 'typed.dll')) -join "`n"
    if ($LASTEXITCODE -or $actual -cne $expected) { throw 'Typed output differs from Node' }

    $unsafe = 'tests/mlir-typed-static-regexp-record-writes.ts'
    $previousPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $strictArguments = @('--backend', 'mlir', '--no-dynamic', $unsafe,
        (Join-Path $directory 'unsafe-typed.dll'))
    $rejection = @(& dotnet compiler/bin/Release/net10.0/tsnetc.dll @strictArguments 2>&1)
    $strictExitCode = $LASTEXITCODE
    $ErrorActionPreference = $previousPreference
    if ($strictExitCode -eq 0 -or ($rejection -join "`n") -notmatch 'Dynamic code is disabled') {
        throw 'The typed backend accepted an any write to the regex field'
    }

    $defaultDll = Join-Path $directory 'unsafe-default.dll'
    & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir $unsafe $defaultDll
    if ($LASTEXITCODE) { throw 'Default compatibility compilation failed' }
    [IO.File]::WriteAllText((Join-Path $directory 'unsafe-default.runtimeconfig.json'), $runtimeConfig)
    $actual = (& dotnet $defaultDll) -join "`n"
    if ($LASTEXITCODE) { throw 'Default compatibility execution failed' }
    $unsafeNodeDirectory = Join-Path $directory 'unsafe-node'
    tsc.cmd $unsafe --strict --target ES2022 --module commonjs --outDir $unsafeNodeDirectory
    if ($LASTEXITCODE) { throw 'Unsafe Node reference compilation failed' }
    [IO.File]::WriteAllText((Join-Path $unsafeNodeDirectory 'package.json'), '{"type":"commonjs"}')
    $expected = (& node (Join-Path $unsafeNodeDirectory 'mlir-typed-static-regexp-record-writes.js')) -join "`n"
    if ($LASTEXITCODE -or $actual -cne $expected) { throw 'Default compatibility output differs from Node' }
    'Static regex record reads use direct typed calls; unsafe writes reject in --no-dynamic and match Node in default mode.'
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
