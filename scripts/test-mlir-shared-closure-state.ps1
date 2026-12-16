param([switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if (-not $SkipBuild) {
        dotnet build compiler -c Release --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Compiler build failed' }
        dotnet build runtime -c Release --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Runtime build failed' }
    }

    $directory = Join-Path $env:TEMP 'tsnet-mlir-shared-closure-state'
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $source = 'tests/mlir-shared-closure-state.ts'
    $nodeDirectory = Join-Path $directory 'node'
    tsc.cmd $source --strict --target ES2022 --module commonjs --outDir $nodeDirectory
    if ($LASTEXITCODE) { throw 'Node compilation failed' }
    $expected = (& node "$nodeDirectory/mlir-shared-closure-state.js") -join "`n"
    if ($LASTEXITCODE) { throw 'Node execution failed' }

    foreach ($mode in @('typed', 'default')) {
        $arguments = @('--backend', 'mlir', '--emit-mlir', "$directory/$mode.mlir")
        if ($mode -eq 'typed') { $arguments += '--no-dynamic' }
        $arguments += @($source, "$directory/$mode.dll")
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll @arguments
        if ($LASTEXITCODE) { throw "$mode compilation failed" }
    }
    $typed = [IO.File]::ReadAllText("$directory/typed.mlir")
    if ($typed -cne [IO.File]::ReadAllText("$directory/default.mlir")) {
        throw 'Default and typed-only compilation emitted different code'
    }
    if ($typed -notmatch 'clr_record_read' -or $typed -notmatch 'clr_record_write' -or
        $typed -match 'func\.call @__tsnet_(get|set|method|call)_') {
        throw 'Expected captured state to use typed record fields and direct calls'
    }

    $runtimeConfig = '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}'
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
    foreach ($mode in @('typed', 'default')) {
        [IO.File]::WriteAllText("$directory/$mode.runtimeconfig.json", $runtimeConfig)
        $actual = (& dotnet "$directory/$mode.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) {
            throw "$mode output differs from Node`nExpected:`n$expected`nActual:`n$actual"
        }
    }
    $expected
} finally { Pop-Location }
