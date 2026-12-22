$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $directory = Join-Path $env:TEMP 'tsnet-mlir-typed-array-truthiness'
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $source = 'tests/mlir-typed-array-truthiness.ts'

    tsc.cmd $source --strict --target ES2022 --module commonjs --outDir "$directory/node"
    if ($LASTEXITCODE) { throw 'Node compilation failed' }
    $expected = (& node "$directory/node/mlir-typed-array-truthiness.js") -join "`n"
    if ($LASTEXITCODE) { throw 'Node execution failed' }

    foreach ($mode in @('typed', 'default')) {
        $arguments = @('--backend', 'mlir', '--emit-mlir', "$directory/$mode.mlir")
        if ($mode -eq 'typed') { $arguments += '--no-dynamic' }
        $arguments += @($source, "$directory/$mode.dll")
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll @arguments
        if ($LASTEXITCODE) { throw "$mode compilation failed" }
    }
    if ([IO.File]::ReadAllText("$directory/typed.mlir") -cne
        [IO.File]::ReadAllText("$directory/default.mlir")) {
        throw 'Default and typed-only compilation emitted different code'
    }
    $typedMlir = [IO.File]::ReadAllText("$directory/typed.mlir")
    foreach ($function in @('chooseOptionalBytes', 'chooseOptionalBytesBlock')) {
        if ($typedMlir -notmatch "func.func @$function`_f\d+\(%a\d+: !tsnet.byte_view\) -> !tsnet.byte_view") {
            throw "$function did not use the typed byte-view ABI"
        }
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

    $openSource = 'tests/mlir-open-array-truthiness.ts'
    tsc.cmd $openSource --strict --target ES2022 --module commonjs --outDir "$directory/open/node"
    if ($LASTEXITCODE) { throw 'Node compilation failed for the any case' }
    $openExpected = (& node "$directory/open/node/mlir-open-array-truthiness.js") -join "`n"
    if ($LASTEXITCODE) { throw 'Node execution failed for the any case' }
    $previous = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $diagnostic = (& dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic `
            $openSource "$directory/open/Typed.dll" 2>&1) -join "`n"
        $status = $LASTEXITCODE
    } finally { $ErrorActionPreference = $previous }
    if ($status -eq 0 -or $diagnostic -notmatch 'Dynamic code is disabled') {
        throw "Expected --no-dynamic to reject the any case`n$diagnostic"
    }
    dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --emit-mlir `
        "$directory/open/Default.mlir" $openSource "$directory/open/Default.dll"
    if ($LASTEXITCODE) { throw 'Compatibility compilation failed for the any case' }
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll "$directory/open" -Force
    [IO.File]::WriteAllText("$directory/open/Default.runtimeconfig.json", $runtimeConfig)
    $openActual = (& dotnet "$directory/open/Default.dll") -join "`n"
    if ($LASTEXITCODE -or $openActual -cne $openExpected) {
        throw "Compatibility output differs from Node`nExpected:`n$openExpected`nActual:`n$openActual"
    }

    Write-Host "PASS typed array truthiness vs Node: $expected"
    Write-Host "PASS any truthiness remains compatible: $openExpected"
} finally {
    Pop-Location
}
