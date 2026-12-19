param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if (-not $SkipBuild) {
        & "$PSScriptRoot/test-mlir-bridge.ps1"
        if ($LASTEXITCODE) { throw 'MLIR bridge build failed' }
        dotnet build compiler -c Release --nologo -v quiet -m:1
        if ($LASTEXITCODE) { throw 'Compiler build failed' }
        dotnet build runtime -c Release --nologo -v quiet -m:1
        if ($LASTEXITCODE) { throw 'Runtime build failed' }
    }

    $directory = Join-Path $root 'artifacts/mlir-native/closed-string-record-lists'
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
    $runtimeConfig = Join-Path $directory 'runtimeconfig.json'
    [IO.File]::WriteAllText($runtimeConfig, '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')

    foreach ($case in @('mlir-closed-string-record-list', 'mlir-string-record-list-sparse')) {
        $source = "tests/$case.ts"
        $nodeDirectory = Join-Path $directory 'node'
        [IO.Directory]::CreateDirectory($nodeDirectory) | Out-Null
        tsc.cmd $source --strict --target ES2022 --module commonjs --outDir $nodeDirectory
        if ($LASTEXITCODE) { throw "TypeScript compilation failed: $case" }
        $expected = (& node (Join-Path $nodeDirectory "$case.js")) -join "`n"
        if ($LASTEXITCODE) { throw "Node failed: $case" }

        $assembly = Join-Path $directory "$case.dll"
        $mlir = Join-Path $directory "$case.mlir"
        dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --emit-mlir $mlir $source $assembly
        if ($LASTEXITCODE) { throw "Default compilation failed: $case" }
        $actual = (& dotnet exec --runtimeconfig $runtimeConfig $assembly) -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "Node output differs: $case`nNode: $expected`nts.net: $actual" }

        $strictAssembly = Join-Path $directory "$case.strict.dll"
        $strictMlir = Join-Path $directory "$case.strict.mlir"
        if ($case -eq 'mlir-closed-string-record-list') {
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic --emit-mlir $strictMlir $source $strictAssembly
            if ($LASTEXITCODE) { throw 'Closed string field was rejected' }
            if ([IO.File]::ReadAllText($mlir) -cne [IO.File]::ReadAllText($strictMlir)) {
                throw 'Default and --no-dynamic emitted different MLIR'
            }
            $strictOutput = (& dotnet exec --runtimeconfig $runtimeConfig $strictAssembly) -join "`n"
            if ($LASTEXITCODE -or $strictOutput -cne $expected) { throw 'Typed output differs from Node' }
            $text = [IO.File]::ReadAllText($mlir)
            if (-not $text.Contains('!tsnet.clr_list<!tsnet.optional_string>') -or
                -not $text.Contains('"tsnet.clr_list_append"') -or
                -not $text.Contains('!tsnet.string_array')) {
                throw 'Expected a CLR list for the closed field and the ordinary string array fallback'
            }
        } else {
            $previous = $ErrorActionPreference
            try {
                $ErrorActionPreference = 'Continue'
                $diagnostic = (& dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic $source $strictAssembly 2>&1) -join "`n"
                $status = $LASTEXITCODE
            } finally { $ErrorActionPreference = $previous }
            if ($status -eq 0 -or $diagnostic -notmatch 'Dynamic code is disabled') {
                throw 'Sparse writes must retain the compatibility path'
            }
        }
        Write-Output "$case matches Node"
    }
} finally {
    Pop-Location
}
