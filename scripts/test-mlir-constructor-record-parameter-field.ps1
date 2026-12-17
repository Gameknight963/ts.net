param([switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if (-not $SkipBuild) {
        dotnet build compiler -c Release --no-restore --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Compiler build failed' }
        dotnet build runtime -c Release --no-restore --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Runtime build failed' }
    }

    $name = 'mlir-constructor-record-parameter-field'
    $directory = Join-Path $root "artifacts/mlir-native/$name"
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $runtimeConfig = '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}'

    foreach ($fixture in @($name, "$name-mismatched-layout", "$name-aliased-constructor")) {
        $source = "tests/$fixture.ts"
        $fixtureDirectory = Join-Path $directory $fixture
        [IO.Directory]::CreateDirectory($fixtureDirectory) | Out-Null
        $nodeDirectory = Join-Path $fixtureDirectory 'node'
        tsc.cmd $source --strict --target ES2022 --module commonjs --outDir $nodeDirectory
        if ($LASTEXITCODE) { throw "Node compilation failed: $fixture" }
        $expected = (& node "$nodeDirectory/$fixture.js") -join "`n"
        if ($LASTEXITCODE) { throw "Node execution failed: $fixture" }

        if ($fixture -eq $name) {
            foreach ($mode in @('typed', 'default')) {
                $args = @('--backend', 'mlir')
                if ($mode -eq 'typed') { $args += '--no-dynamic' }
                $args += @('--emit-mlir', "$fixtureDirectory/$mode.mlir", $source, "$fixtureDirectory/$mode.dll")
                & dotnet compiler/bin/Release/net10.0/tsnetc.dll @args
                if ($LASTEXITCODE) { throw "Compiler failed: $mode" }
            }
            $typed = [IO.File]::ReadAllText("$fixtureDirectory/typed.mlir")
            if ($typed -cne [IO.File]::ReadAllText("$fixtureDirectory/default.mlir")) {
                throw 'Default and typed-only compilation emitted different code'
            }
            if ($typed -notmatch '!tsnet\.clr_record<' -or
                $typed -notmatch '"tsnet\.clr_record_read"' -or
                $typed -notmatch 'func\.call @__tsnet_regexp_test\(' -or
                [regex]::IsMatch($typed, 'func\.call @__tsnet_(?:resolve_this|property_get|index_get|call_function)\(')) {
                throw 'Expected direct class-field, record, and RegExp access'
            }
            $assemblies = @('typed', 'default')
        } else {
            $previous = $ErrorActionPreference
            try {
                $ErrorActionPreference = 'Continue'
                $diagnostic = (& dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic $source "$fixtureDirectory/rejected.dll" 2>&1) -join "`n"
                $status = $LASTEXITCODE
            } finally { $ErrorActionPreference = $previous }
            if ($status -eq 0 -or $diagnostic -notmatch 'Dynamic code is disabled') {
                throw "Expected strict rejection: $fixture"
            }
            & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --emit-mlir "$fixtureDirectory/default.mlir" $source "$fixtureDirectory/default.dll"
            if ($LASTEXITCODE) { throw "Compatibility compilation failed: $fixture" }
            $assemblies = @('default')
        }

        Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $fixtureDirectory -Force
        foreach ($assembly in $assemblies) {
            [IO.File]::WriteAllText("$fixtureDirectory/$assembly.runtimeconfig.json", $runtimeConfig)
            $actual = (& dotnet "$fixtureDirectory/$assembly.dll") -join "`n"
            if ($LASTEXITCODE -or $actual -cne $expected) {
                throw "Output differs from Node: $fixture ($assembly)`nExpected:`n$expected`nActual:`n$actual"
            }
        }
    }
} finally {
    Pop-Location
}
