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

    $directory = Join-Path $env:TEMP ('tsnet-union-record-list-return-' + [guid]::NewGuid().ToString('N'))
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $source = 'tests/mlir-typed-union-record-list-return.ts'
    $nodeDirectory = Join-Path $directory 'node'
    tsc.cmd $source --strict --target ES2022 --module commonjs --outDir $nodeDirectory
    if ($LASTEXITCODE) { throw 'Node reference compilation failed' }
    [IO.File]::WriteAllText((Join-Path $nodeDirectory 'package.json'), '{"type":"commonjs"}')
    $expected = (& node (Join-Path $nodeDirectory 'mlir-typed-union-record-list-return.js')) -join "`n"
    if ($LASTEXITCODE) { throw 'Node reference execution failed' }

    foreach ($mode in @('typed', 'default')) {
        $arguments = @('--backend', 'mlir', '--emit-mlir', (Join-Path $directory "$mode.mlir"))
        if ($mode -eq 'typed') { $arguments += '--no-dynamic' }
        $arguments += @($source, (Join-Path $directory "$mode.dll"))
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll @arguments
        if ($LASTEXITCODE) { throw "$mode compilation failed" }
    }
    $typedMlir = [IO.File]::ReadAllText((Join-Path $directory 'typed.mlir'))
    if ($typedMlir -cne [IO.File]::ReadAllText((Join-Path $directory 'default.mlir'))) {
        throw 'Typed and default modes emitted different code'
    }
    if ($typedMlir -notmatch 'tsnet\.clr_record_list<' -or
        $typedMlir -match 'func\.call @__tsnet_(array|get_property|method_|call_)\(') {
        throw 'Expected a typed record list without dynamic array or property calls'
    }

    $runtimeConfig = '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}'
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
    foreach ($mode in @('typed', 'default')) {
        [IO.File]::WriteAllText((Join-Path $directory "$mode.runtimeconfig.json"), $runtimeConfig)
        $actual = (& dotnet (Join-Path $directory "$mode.dll")) -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "$mode output differs from Node" }
    }

    $unsafe = 'tests/mlir-typed-union-record-list-return-mutation.ts'
    $unsafeNodeDirectory = Join-Path $directory 'unsafe-node'
    tsc.cmd $unsafe --strict --target ES2022 --module commonjs --outDir $unsafeNodeDirectory
    if ($LASTEXITCODE) { throw 'Node mutation reference compilation failed' }
    [IO.File]::WriteAllText((Join-Path $unsafeNodeDirectory 'package.json'), '{"type":"commonjs"}')
    $unsafeExpected = (& node (Join-Path $unsafeNodeDirectory 'mlir-typed-union-record-list-return-mutation.js')) -join "`n"
    if ($LASTEXITCODE) { throw 'Node mutation reference execution failed' }
    $previousPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $unsafeTypedDll = Join-Path $directory 'unsafe-typed.dll'
    $unsafeStrictArguments = @('--backend', 'mlir', '--no-dynamic', $unsafe, $unsafeTypedDll)
    $rejection = @(& dotnet compiler/bin/Release/net10.0/tsnetc.dll @unsafeStrictArguments 2>&1)
    $strictExitCode = $LASTEXITCODE
    $ErrorActionPreference = $previousPreference
    if ($strictExitCode -eq 0 -or ($rejection -join "`n") -notmatch 'Dynamic code is disabled') {
        throw 'The typed backend accepted mutation through an indexed union record'
    }
    $unsafeDefaultDll = Join-Path $directory 'unsafe-default.dll'
    & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir $unsafe $unsafeDefaultDll
    if ($LASTEXITCODE) { throw 'Default mutation compatibility compilation failed' }
    [IO.File]::WriteAllText((Join-Path $directory 'unsafe-default.runtimeconfig.json'), $runtimeConfig)
    $unsafeActual = (& dotnet $unsafeDefaultDll) -join "`n"
    if ($LASTEXITCODE -or $unsafeActual -cne $unsafeExpected) {
        throw 'Default mutation compatibility output differs from Node'
    }

    'Read-only uses of directly returned record-union arrays use typed lists; indexed row mutation keeps compatibility behavior.'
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
