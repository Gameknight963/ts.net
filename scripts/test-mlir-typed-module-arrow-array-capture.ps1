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

    $directory = Join-Path $env:TEMP ('tsnet-module-arrow-array-capture-' + [guid]::NewGuid().ToString('N'))
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $runtimeConfig = '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}'
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force

    foreach ($case in @(
        @{ Name = 'mlir-typed-module-arrow-array-capture'; ExpectTyped = $true },
        @{ Name = 'mlir-typed-module-arrow-array-capture-before-init'; ExpectTyped = $false }
    )) {
        $source = "tests/$($case.Name).ts"
        $nodeDirectory = Join-Path $directory "$($case.Name)-node"
        [IO.Directory]::CreateDirectory($nodeDirectory) | Out-Null
        tsc.cmd $source --strict --target ES2022 --module commonjs --outDir $nodeDirectory
        if ($LASTEXITCODE) { throw "Node reference compilation failed: $($case.Name)" }
        [IO.File]::WriteAllText((Join-Path $nodeDirectory 'package.json'), '{"type":"commonjs"}')
        $expected = (& node (Join-Path $nodeDirectory "$($case.Name).js")) -join "`n"
        if ($LASTEXITCODE) { throw "Node reference execution failed: $($case.Name)" }

        $typedArguments = @('--backend', 'mlir', '--no-dynamic', '--emit-mlir',
            (Join-Path $directory "$($case.Name).typed.mlir"), $source,
            (Join-Path $directory "$($case.Name).typed.dll"))
        $previousPreference = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        $typedOutput = @(& dotnet compiler/bin/Release/net10.0/tsnetc.dll @typedArguments 2>&1)
        $typedExitCode = $LASTEXITCODE
        $ErrorActionPreference = $previousPreference
        if ($case.ExpectTyped) {
            if ($typedExitCode) { throw "Strict compilation failed: $($typedOutput -join "`n")" }
        } elseif ($typedExitCode -eq 0 -or ($typedOutput -join "`n") -notmatch 'runtime lexical frame|Dynamic code is disabled') {
            throw 'The typed backend accepted a captured array read before initialization'
        }

        $defaultMlir = Join-Path $directory "$($case.Name).default.mlir"
        $defaultDll = Join-Path $directory "$($case.Name).default.dll"
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --emit-mlir $defaultMlir $source $defaultDll
        if ($LASTEXITCODE) { throw "Default compilation failed: $($case.Name)" }
        [IO.File]::WriteAllText((Join-Path $directory "$($case.Name).default.runtimeconfig.json"), $runtimeConfig)
        $actual = (& dotnet $defaultDll) -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "Default output differs from Node: $($case.Name)" }

        if ($case.ExpectTyped) {
            $typedMlir = Join-Path $directory "$($case.Name).typed.mlir"
            if ([IO.File]::ReadAllText($typedMlir) -cne [IO.File]::ReadAllText($defaultMlir)) {
                throw 'Typed and default modes emitted different code'
            }
            $mlir = [IO.File]::ReadAllText($typedMlir)
            if ($mlir -notmatch 'memref<1x!tsnet.uint8_array, "tsnet.byref">' -or
                $mlir -notmatch 'func.call @ensureSize_f\d+\(' -or
                $mlir -match 'tsnet.make_function|func.call @__tsnet_frame_|func.call @__tsnet_get_property|func.call @__tsnet_method_') {
                throw 'Expected a typed by-reference array capture and direct closure call'
            }
            [IO.File]::WriteAllText((Join-Path $directory "$($case.Name).typed.runtimeconfig.json"), $runtimeConfig)
            $actual = (& dotnet (Join-Path $directory "$($case.Name).typed.dll")) -join "`n"
            if ($LASTEXITCODE -or $actual -cne $expected) { throw 'Strict output differs from Node' }
        }
        Write-Output "$($case.Name): Node parity and capture boundary passed"
    }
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
