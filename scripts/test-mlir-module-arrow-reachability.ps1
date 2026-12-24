$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.dll'
$runtime = Join-Path $root 'runtime/bin/Release/net10.0/Tsnet.Runtime.dll'
$temp = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-module-arrow-reachability-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp | Out-Null
try {
    $runtimeConfig = Join-Path $temp 'runtimeconfig.json'
    [IO.File]::WriteAllText($runtimeConfig, '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')

    foreach ($fixture in @('mlir-typed-module-arrow-dead-captures', 'mlir-typed-module-arrow-live-captures')) {
        $source = Join-Path $root "tests/$fixture.ts"
        $directory = Join-Path $temp $fixture
        New-Item -ItemType Directory -Path $directory | Out-Null
        Copy-Item -LiteralPath $runtime -Destination $directory

        $nodeDirectory = Join-Path $directory 'node'
        New-Item -ItemType Directory -Path $nodeDirectory | Out-Null
        & tsc.cmd $source --strict --target ES2022 --module commonjs --outDir $nodeDirectory
        if ($LASTEXITCODE -ne 0) { throw "TypeScript compilation failed: $fixture" }
        $nodeScript = Join-Path $nodeDirectory "$fixture.js"
        $nodeCommonJs = Join-Path $nodeDirectory "$fixture.cjs"
        Copy-Item -LiteralPath $nodeScript -Destination $nodeCommonJs
        $nodeOutput = (& node $nodeCommonJs) -join "`n"
        if ($LASTEXITCODE -ne 0) { throw "Node failed: $fixture" }

        $strictAssembly = Join-Path $directory 'strict.dll'
        $strictMlir = Join-Path $directory 'strict.mlir'
        $previousPreference = $ErrorActionPreference
        try {
            $ErrorActionPreference = 'Continue'
            $strictOutput = @(& dotnet $compiler --backend mlir --no-dynamic --emit-mlir $strictMlir $source $strictAssembly 2>&1 | ForEach-Object { $_.ToString() })
            $strictExit = $LASTEXITCODE
        }
        finally { $ErrorActionPreference = $previousPreference }

        if ($fixture -eq 'mlir-typed-module-arrow-dead-captures') {
            if ($strictExit -ne 0) { throw "An unused arrow blocked typed compilation: $($strictOutput -join "`n")" }
            $ir = [IO.File]::ReadAllText($strictMlir)
            if ($ir -match 'deadWorkerFactory' -or
                $ir -notmatch 'func\.func private @readFirstByte_f\d+\(\) -> !tsnet\.number' -or
                $ir -notmatch '"tsnet\.static_read"\(\) \{slot = "\d+"\} : \(\) -> !tsnet\.uint8_array' -or
                $ir -match 'func\.call @__tsnet_frame_') {
                throw 'The live byte read did not stay on typed static storage.'
            }
            $defaultAssembly = Join-Path $directory 'default.dll'
            $defaultMlir = Join-Path $directory 'default.mlir'
            & dotnet $compiler --backend mlir --emit-mlir $defaultMlir $source $defaultAssembly
            if ($LASTEXITCODE -ne 0) { throw 'Default compilation failed for the dead-arrow fixture.' }
            if ((Get-FileHash $strictMlir -Algorithm SHA256).Hash -ne
                (Get-FileHash $defaultMlir -Algorithm SHA256).Hash) {
                throw 'Default and no-dynamic emitted different MLIR for the dead-arrow fixture.'
            }
            $strictResult = (& dotnet exec --runtimeconfig $runtimeConfig $strictAssembly) -join "`n"
            if ($LASTEXITCODE -ne 0 -or $strictResult -cne $nodeOutput) { throw 'Strict output differed from Node.' }
            $defaultResult = (& dotnet exec --runtimeconfig $runtimeConfig $defaultAssembly) -join "`n"
            if ($LASTEXITCODE -ne 0 -or $defaultResult -cne $nodeOutput) { throw 'Default output differed from Node.' }
            Write-Output "Unused module arrow: strict/default and Node match ($nodeOutput)."
        }
        else {
            if ($strictExit -eq 0 -or ($strictOutput -join "`n") -notmatch 'Dynamic code is disabled') {
                throw 'A live module-arrow dependency was incorrectly erased.'
            }
            $defaultAssembly = Join-Path $directory 'default.dll'
            & dotnet $compiler --backend mlir $source $defaultAssembly
            if ($LASTEXITCODE -ne 0) { throw 'Default compatibility compilation failed for the live-arrow fixture.' }
            $defaultResult = (& dotnet exec --runtimeconfig $runtimeConfig $defaultAssembly) -join "`n"
            if ($LASTEXITCODE -ne 0 -or $defaultResult -cne $nodeOutput) { throw 'Compatibility output differed from Node.' }
            Write-Output "Live module-arrow dependency: strict rejects; default and Node match ($nodeOutput)."
        }
    }
}
finally {
    $resolved = [IO.Path]::GetFullPath($temp)
    $parent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if ($resolved.StartsWith($parent, [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
