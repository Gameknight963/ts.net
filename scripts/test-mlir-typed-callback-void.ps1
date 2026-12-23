$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
Push-Location $repoRoot
try {
    dotnet build compiler -c Release --nologo -v quiet -p:UseSharedCompilation=false
    if ($LASTEXITCODE) { throw 'Compiler build failed' }

    $outputRoot = Join-Path $repoRoot 'artifacts/mlir-typed-callback-void'
    [IO.Directory]::CreateDirectory($outputRoot) | Out-Null
    $runtimeConfig = '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}'

    foreach ($fixture in @('mlir-typed-callback-void-return-compat', 'mlir-typed-callback-void-mixed-results')) {
        $output = Join-Path $outputRoot $fixture
        [IO.Directory]::CreateDirectory($output) | Out-Null
        $source = "tests/$fixture.ts"
        $nodeDirectory = Join-Path $output 'node'
        tsc.cmd $source --strict --target ES2022 --module commonjs --lib ESNext,DOM --outDir $nodeDirectory
        if ($LASTEXITCODE) { throw "TypeScript reference compilation failed: $fixture" }
        $expected = (& node (Join-Path $nodeDirectory "$fixture.js")) -join "`n"
        if ($LASTEXITCODE) { throw "Node failed: $fixture" }

        if ($fixture -eq 'mlir-typed-callback-void-return-compat') {
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --no-dynamic --emit-mlir (Join-Path $output 'typed.mlir') $source (Join-Path $output 'Typed.dll')
            if ($LASTEXITCODE) { throw 'Typed compilation failed for the value-returning callback' }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir (Join-Path $output 'default.mlir') $source (Join-Path $output 'Default.dll')
            if ($LASTEXITCODE) { throw 'Default compilation failed for the value-returning callback' }
            if ((Get-FileHash (Join-Path $output 'typed.mlir')).Hash -ne (Get-FileHash (Join-Path $output 'default.mlir')).Hash) {
                throw 'Default and --no-dynamic compilation emitted different typed MLIR'
            }
            $ir = [IO.File]::ReadAllText((Join-Path $output 'typed.mlir'))
            $method = [regex]::Match($ir, '(?ms)^  func.func (?:private )?@invoke_f\d+\(.*?^  \}').Value
            if (!$method.Contains('!tsnet.clr_record<') -or
                !$method.Contains('"tsnet.clr_record_read"(') -or
                !$method.Contains('"tsnet.clr_delegate_call"(') -or
                $method.Contains('call @__tsnet_object_fields') -or
                !$ir.Contains('!tsnet.clr_delegate<(!tsnet.number) -> !tsnet.number>')) {
                throw 'Expected the callback field and call to retain their concrete typed delegate ABI'
            }
            $assembly = Join-Path $output 'Typed.dll'
        } else {
            $previousPreference = $ErrorActionPreference
            try {
                $ErrorActionPreference = 'Continue'
                $diagnostic = (& dotnet compiler/bin/Release/net10.0/tsnetc.dll --no-dynamic --emit-mlir (Join-Path $output 'rejected.mlir') $source (Join-Path $output 'Rejected.dll') 2>&1) -join "`n"
                $strictExit = $LASTEXITCODE
            } finally {
                $ErrorActionPreference = $previousPreference
            }
            if ($strictExit -eq 0 -or $diagnostic -notmatch 'Dynamic code is disabled') {
                throw 'Expected incompatible callback return layouts to require compatibility mode'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir (Join-Path $output 'compat.mlir') $source (Join-Path $output 'Compat.dll')
            if ($LASTEXITCODE) { throw 'Compatibility compilation failed for mixed callback results' }
            $assembly = Join-Path $output 'Compat.dll'
        }

        Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $output -Force
        $assemblyName = [IO.Path]::GetFileNameWithoutExtension($assembly)
        [IO.File]::WriteAllText((Join-Path $output "$assemblyName.runtimeconfig.json"), $runtimeConfig)
        $actual = (& dotnet $assembly) -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) {
            throw "Runtime output differed from Node for $fixture`nActual:`n$actual`nNode:`n$expected"
        }
        Write-Output "PASS $fixture"
    }
} finally {
    Pop-Location
}
