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

    $directory = Join-Path $env:TEMP 'tsnet-mlir-returned-record-closure'
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $source = 'tests/mlir-returned-record-closure.ts'
    $nodeDirectory = Join-Path $directory 'node'
    tsc.cmd $source --strict --target ES2022 --module commonjs --outDir $nodeDirectory
    if ($LASTEXITCODE) { throw 'Node compilation failed' }
    $expected = (& node "$nodeDirectory/mlir-returned-record-closure.js") -join "`n"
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
    if ($typed -notmatch 'clr_record_read' -or
        $typed -match 'lexical_frame|make_function|clr_number_delegate|func\.call @__tsnet_(get|set|method|call)_') {
        throw 'Expected the returned closure to capture and read the typed record directly'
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

    $escapeSource = 'tests/mlir-returned-record-closure-escape.ts'
    $escapeNodeDirectory = Join-Path $directory 'escape-node'
    tsc.cmd $escapeSource --strict --target ES2022 --module commonjs --outDir $escapeNodeDirectory
    if ($LASTEXITCODE) { throw 'Escaping closure Node compilation failed' }
    $escapeExpected = (& node "$escapeNodeDirectory/mlir-returned-record-closure-escape.js") -join "`n"
    if ($LASTEXITCODE) { throw 'Escaping closure Node execution failed' }
    $previous = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $diagnostic = (& dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic `
            $escapeSource "$directory/escape-typed.dll" 2>&1) -join "`n"
        $status = $LASTEXITCODE
    } finally { $ErrorActionPreference = $previous }
    if ($status -eq 0 -or $diagnostic -notmatch 'Dynamic code is disabled') {
        throw "An escaping closure unexpectedly passed --no-dynamic`n$diagnostic"
    }
    & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir $escapeSource "$directory/escape-default.dll"
    if ($LASTEXITCODE) { throw 'Compatibility compilation of the escaping closure failed' }
    [IO.File]::WriteAllText("$directory/escape-default.runtimeconfig.json", $runtimeConfig)
    $escapeActual = (& dotnet "$directory/escape-default.dll") -join "`n"
    if ($LASTEXITCODE -or $escapeActual -cne $escapeExpected) {
        throw "Compatibility output differs from Node`nExpected:`n$escapeExpected`nActual:`n$escapeActual"
    }
    $expected
} finally { Pop-Location }
