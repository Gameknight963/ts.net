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

    $directory = Join-Path $env:TEMP 'tsnet-mlir-typed-byte-array-returned-closure'
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $source = 'tests/mlir-typed-byte-array-returned-closure.ts'
    $nodeDirectory = Join-Path $directory 'node'
    tsc.cmd $source --strict --target ES2022 --module commonjs --outDir $nodeDirectory
    if ($LASTEXITCODE) { throw 'Node compilation failed' }
    $expected = (& node "$nodeDirectory/mlir-typed-byte-array-returned-closure.js") -join "`n"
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
    if ($typed -notmatch 'func\.call @makeReader_f\d+\([^\r\n]*!tsnet\.uint8_array' -or
        $typed -notmatch 'func\.call @function__f\d+\([^\r\n]*!tsnet\.uint8_array, !tsnet\.number\) -> !tsnet\.number') {
        throw 'The returned reader should carry a typed byte array into a direct typed call'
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

    $reassignedSource = 'tests/mlir-typed-byte-array-returned-closure-reassigned-before.ts'
    $reassignedNodeDirectory = Join-Path $directory 'reassigned-before/node'
    [IO.Directory]::CreateDirectory($reassignedNodeDirectory) | Out-Null
    tsc.cmd $reassignedSource --strict --target ES2022 --module commonjs --outDir $reassignedNodeDirectory
    if ($LASTEXITCODE) { throw 'Node compilation failed for the reassigned-capture case' }
    $reassignedExpected = (& node "$reassignedNodeDirectory/mlir-typed-byte-array-returned-closure-reassigned-before.js") -join "`n"
    if ($LASTEXITCODE) { throw 'Node execution failed for the reassigned-capture case' }

    foreach ($mode in @('typed', 'default')) {
        $arguments = @('--backend', 'mlir', '--emit-mlir', "$directory/reassigned-before/$mode.mlir")
        if ($mode -eq 'typed') { $arguments += '--no-dynamic' }
        $arguments += @($reassignedSource, "$directory/reassigned-before/$mode.dll")
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll @arguments
        if ($LASTEXITCODE) { throw "$mode compilation failed for the reassigned-capture case" }
    }
    $reassignedTyped = [IO.File]::ReadAllText("$directory/reassigned-before/typed.mlir")
    if ($reassignedTyped -cne [IO.File]::ReadAllText("$directory/reassigned-before/default.mlir")) {
        throw 'Default and typed-only compilation emitted different code for the reassigned-capture case'
    }
    if ($reassignedTyped -notmatch 'func.call @makeReader_f\d+\([^\r\n]*!tsnet.uint8_array' -or
        $reassignedTyped -notmatch 'func.call @function__f\d+\([^\r\n]*!tsnet.uint8_array, !tsnet.number\) -> !tsnet.number') {
        throw 'The reassigned reader should use typed byte-array storage and a direct typed call'
    }
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll "$directory/reassigned-before" -Force
    foreach ($mode in @('typed', 'default')) {
        [IO.File]::WriteAllText("$directory/reassigned-before/$mode.runtimeconfig.json", $runtimeConfig)
        $actual = (& dotnet "$directory/reassigned-before/$mode.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $reassignedExpected) {
            throw "$mode output differs from Node for the reassigned-capture case`nExpected:`n$reassignedExpected`nActual:`n$actual"
        }
    }

    foreach ($negative in @(
        @{ Source = 'tests/mlir-typed-byte-array-returned-closure-reassigned.ts'; Diagnostic = 'Dynamic code is disabled' },
        @{ Source = 'tests/mlir-typed-byte-array-returned-closure-view.ts'; Diagnostic = 'Dynamic code is disabled' },
        @{ Source = 'tests/mlir-typed-byte-array-returned-closure-open.ts'; Diagnostic = 'Dynamic code is disabled' })) {
        $previous = $ErrorActionPreference
        try {
            $ErrorActionPreference = 'Continue'
            $diagnostic = (& dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic `
                $negative.Source "$directory/Rejected.dll" 2>&1) -join "`n"
            $status = $LASTEXITCODE
        } finally { $ErrorActionPreference = $previous }
        if ($status -eq 0 -or $diagnostic -notmatch $negative.Diagnostic) {
            throw "Expected typed-only compilation to reject $($negative.Source)`n$diagnostic"
        }
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir $negative.Source "$directory/Compatibility.dll"
        if ($LASTEXITCODE) { throw "Compatibility compilation failed for $($negative.Source)" }
    }
} finally { Pop-Location }
