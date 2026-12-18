$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $directory = Join-Path $env:TEMP ('tsnet-mlir-local-function-captures-' + [guid]::NewGuid().ToString('N'))
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    try {
        Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
        $runtimeConfig = '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}'
        $source = 'tests/mlir-local-function-captures.ts'
        $nodeDirectory = Join-Path $directory 'node'
        [IO.Directory]::CreateDirectory($nodeDirectory) | Out-Null
        tsc.cmd $source --strict --target ES2022 --module commonjs --outDir $nodeDirectory
        if ($LASTEXITCODE) { throw 'Node reference compilation failed for local function captures.' }
        $expected = (& node (Join-Path $nodeDirectory 'mlir-local-function-captures.js')) -join "`n"
        if ($LASTEXITCODE) { throw 'Node reference failed for local function captures.' }

        foreach ($mode in @('typed', 'default')) {
            $arguments = @('--backend', 'mlir', '--emit-mlir', (Join-Path $directory "$mode.mlir"))
            if ($mode -eq 'typed') { $arguments += '--no-dynamic' }
            $arguments += @($source, (Join-Path $directory "$mode.dll"))
            & dotnet compiler/bin/Release/net10.0/tsnetc.dll @arguments
            if ($LASTEXITCODE) { throw "$mode compilation failed for local function captures." }
            [IO.File]::WriteAllText((Join-Path $directory "$mode.runtimeconfig.json"), $runtimeConfig)
            $actual = (& dotnet (Join-Path $directory "$mode.dll")) -join "`n"
            if ($LASTEXITCODE -or $actual -cne $expected) {
                throw "$mode output differs from Node. Expected [$expected], actual [$actual]."
            }
        }
        $typedMlir = [IO.File]::ReadAllText((Join-Path $directory 'typed.mlir'))
        if ((Get-FileHash (Join-Path $directory 'typed.mlir')).Hash -ne
            (Get-FileHash (Join-Path $directory 'default.mlir')).Hash) {
            throw 'Default and --no-dynamic emitted different local-function code.'
        }
        $update = [regex]::Match($typedMlir, '(?ms)^  func.func (?:private )?@updateParameter_f\d+\(.*?^  \}').Value
        $add = [regex]::Match($typedMlir, '(?ms)^  func.func (?:private )?@add_f\d+\(.*?^  \}').Value
        if (!$update.Contains('func.call @add_f') -or !$update.Contains('!tsnet.clr_record') -or
            !$add.Contains('!tsnet.clr_record') -or $update.Contains('__tsnet_frame_') -or $add.Contains('__tsnet_frame_')) {
            throw 'Expected direct local calls with a typed shared capture cell.'
        }

        $escapeSource = 'tests/mlir-local-function-capture-escape.ts'
        $escapeNode = Join-Path $directory 'escape-node'
        [IO.Directory]::CreateDirectory($escapeNode) | Out-Null
        tsc.cmd $escapeSource --strict --target ES2022 --module commonjs --outDir $escapeNode
        if ($LASTEXITCODE) { throw 'Node reference compilation failed for the escaping local function.' }
        $escapeExpected = (& node (Join-Path $escapeNode 'mlir-local-function-capture-escape.js')) -join "`n"
        if ($LASTEXITCODE) { throw 'Node reference failed for the escaping local function.' }
        $previous = $ErrorActionPreference
        try {
            $ErrorActionPreference = 'Continue'
            $strictErrors = @(& dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic `
                $escapeSource (Join-Path $directory 'escape-typed.dll') 2>&1 | ForEach-Object { $_.ToString() })
            $strictExit = $LASTEXITCODE
        } finally { $ErrorActionPreference = $previous }
        if ($strictExit -eq 0 -or ($strictErrors -join "`n") -notmatch 'runtime lexical frame') {
            throw 'An escaping local function unexpectedly passed --no-dynamic.'
        }
        $escapeAssembly = Join-Path $directory 'escape-default.dll'
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir $escapeSource $escapeAssembly
        if ($LASTEXITCODE) { throw 'Compatibility compilation failed for the escaping local function.' }
        [IO.File]::WriteAllText((Join-Path $directory 'escape-default.runtimeconfig.json'), $runtimeConfig)
        $escapeActual = (& dotnet $escapeAssembly) -join "`n"
        if ($LASTEXITCODE -or $escapeActual -cne $escapeExpected) {
            throw "Compatibility output differs from Node. Expected [$escapeExpected], actual [$escapeActual]."
        }
        Write-Output "PASS local function captures: typed and default match Node [$expected]; escaping function stays on compatibility path [$escapeExpected]"
    } finally { Remove-Item -LiteralPath $directory -Recurse -Force }
} finally { Pop-Location }
