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

    $directory = Join-Path $env:TEMP 'tsnet-mlir-private-method-calls'
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $source = 'tests/mlir-private-method-calls.ts'
    $nodeDirectory = Join-Path $directory 'node'
    tsc.cmd $source --strict --target ES2022 --module ES2022 --outDir $nodeDirectory
    if ($LASTEXITCODE) { throw 'Node compilation failed' }
    $expected = (& node "$nodeDirectory/mlir-private-method-calls.js") -join "`n"
    if ($LASTEXITCODE) { throw 'Node failed' }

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

    $methodStart = $typed.IndexOf('func.func private @Counter_increment')
    if ($methodStart -lt 0) { throw 'Counter.increment body was not emitted' }
    $methodEnd = $typed.IndexOf("`n  }", $methodStart)
    if ($methodEnd -lt 0) { throw 'Counter.increment body was not closed' }
    $methodBody = $typed.Substring($methodStart, $methodEnd - $methodStart)
    if ($methodBody -notmatch 'func\.call @Counter__f\d+\(' -or
        $methodBody.Contains('@__tsnet_call_function')) {
        throw 'Private call did not lower to a direct call to its typed method body'
    }

    foreach ($methodName in @('incrementLater', 'readLater')) {
        $arrowStart = $typed.IndexOf("func.func private @Counter_${methodName}")
        if ($arrowStart -lt 0) { throw "Counter.$methodName was not emitted" }
        $arrowEnd = $typed.IndexOf("`n  }", $arrowStart)
        if ($arrowEnd -lt 0) { throw "Counter.$methodName body was not closed" }
        $arrowBody = $typed.Substring($arrowStart, $arrowEnd - $arrowStart)
        if ($arrowBody -notmatch 'func\.call @Counter__f\d+\(' -or
            $arrowBody.Contains('@__tsnet_private_get') -or
            $arrowBody.Contains('@__tsnet_call_function') -or
            $arrowBody.Contains('@__tsnet_frame_read_slot')) {
            throw "Local private-call arrow in $methodName did not inline to a typed method call"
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

    $escapeSource = 'tests/mlir-private-arrow-escape.ts'
    $escapeNodeDirectory = Join-Path $directory 'escape-node'
    tsc.cmd $escapeSource --strict --target ES2022 --module ES2022 --outDir $escapeNodeDirectory
    if ($LASTEXITCODE) { throw 'Escaping-arrow Node compilation failed' }
    $escapeExpected = (& node "$escapeNodeDirectory/mlir-private-arrow-escape.js") -join "`n"
    if ($LASTEXITCODE) { throw 'Escaping-arrow Node execution failed' }
    & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir $escapeSource "$directory/escape.dll"
    if ($LASTEXITCODE) { throw 'Escaping-arrow compatibility compilation failed' }
    [IO.File]::WriteAllText("$directory/escape.runtimeconfig.json", $runtimeConfig)
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
    $escapeActual = (& dotnet "$directory/escape.dll") -join "`n"
    if ($LASTEXITCODE -or $escapeActual -cne $escapeExpected) {
        throw "Escaping-arrow compatibility output differs from Node`nExpected:`n$escapeExpected`nActual:`n$escapeActual"
    }
    $previousErrorActionPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $null = & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic $escapeSource "$directory/escape-typed.dll" 2>&1
        $escapeTypedExit = $LASTEXITCODE
    } finally { $ErrorActionPreference = $previousErrorActionPreference }
    if ($escapeTypedExit -eq 0) { throw 'An escaping private-call arrow unexpectedly passed --no-dynamic' }
} finally { Pop-Location }
