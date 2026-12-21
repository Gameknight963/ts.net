$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $directory = Join-Path $env:TEMP ('tsnet-mlir-local-function-alias-' + [guid]::NewGuid().ToString('N'))
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    try {
        Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
        $runtimeConfig = '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}'

        function Get-NodeOutput([string]$source, [string]$stem) {
            $nodeDirectory = Join-Path $directory ("node-$stem")
            [IO.Directory]::CreateDirectory($nodeDirectory) | Out-Null
            tsc.cmd $source --strict --target ES2022 --module commonjs --outDir $nodeDirectory
            if ($LASTEXITCODE) { throw "Node reference compilation failed for $stem." }
            $script = Join-Path $nodeDirectory ((Split-Path -Leaf $source) -replace '\.ts$', '.js')
            $output = (& node $script) -join "`n"
            if ($LASTEXITCODE) { throw "Node reference failed for $stem." }
            return $output
        }

        function Compile-And-Run([string]$source, [string]$stem, [bool]$typed) {
            $assembly = Join-Path $directory "$stem.dll"
            $mlir = Join-Path $directory "$stem.mlir"
            $arguments = @('--backend', 'mlir', '--emit-mlir', $mlir)
            if ($typed) { $arguments += '--no-dynamic' }
            $arguments += @($source, $assembly)
            & dotnet compiler/bin/Release/net10.0/tsnetc.dll @arguments
            if ($LASTEXITCODE) { throw "$stem compilation failed." }
            [IO.File]::WriteAllText((Join-Path $directory "$stem.runtimeconfig.json"), $runtimeConfig)
            $output = (& dotnet $assembly) -join "`n"
            if ($LASTEXITCODE) { throw "$stem execution failed." }
            return @{ Output = $output; Mlir = [IO.File]::ReadAllText($mlir) }
        }

        $positiveSource = 'tests/mlir-closure-factory-alias.ts'
        $positiveExpected = Get-NodeOutput $positiveSource 'positive'
        $typed = Compile-And-Run $positiveSource 'positive-typed' $true
        $default = Compile-And-Run $positiveSource 'positive-default' $false
        if ($typed.Output -cne $positiveExpected -or $default.Output -cne $positiveExpected) {
            throw "Local function aliases differ from Node. Expected [$positiveExpected], typed [$($typed.Output)], default [$($default.Output)]."
        }
        if ($typed.Mlir -cne $default.Mlir) { throw 'Default and --no-dynamic emitted different local alias code.' }
        foreach ($name in @('readThroughAlias', 'readThroughAliasChain', 'readThroughDirectAndAlias')) {
            $body = [regex]::Match($typed.Mlir, "(?ms)^  func.func @$name`_f\d+\(.*?^  \}").Value
            if (!$body -or $body.Contains('__tsnet_frame_') -or $body.Contains('tsnet.make_function')) {
                throw "Expected $name to call the typed factory without a runtime frame or function wrapper."
            }
        }

        foreach ($fallbackSource in @(
            'tests/mlir-local-function-alias-reassigned.ts',
            'tests/mlir-local-function-alias-captured.ts',
            'tests/mlir-local-function-alias-identity.ts')) {
            $stem = [IO.Path]::GetFileNameWithoutExtension($fallbackSource)
            $fallbackExpected = Get-NodeOutput $fallbackSource $stem
            $previous = $ErrorActionPreference
            try {
                $ErrorActionPreference = 'Continue'
                $errors = @(& dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic `
                    $fallbackSource (Join-Path $directory "$stem-typed.dll") 2>&1 | ForEach-Object { $_.ToString() })
                $strictExit = $LASTEXITCODE
            } finally { $ErrorActionPreference = $previous }
            if ($strictExit -eq 0 -or ($errors -join "`n") -notmatch 'runtime lexical frame') {
                throw "$stem unexpectedly passed --no-dynamic or was rejected for an unrelated reason."
            }
            $fallback = Compile-And-Run $fallbackSource "$stem-default" $false
            if ($fallback.Output -cne $fallbackExpected) {
                throw "$stem compatibility output differs from Node. Expected [$fallbackExpected], actual [$($fallback.Output)]."
            }
        }

        Write-Output "PASS local function aliases: direct, chained, and mixed calls use identical typed code [$positiveExpected]; reassigned, captured, and identity-observed aliases retain compatibility behavior."
    } finally { Remove-Item -LiteralPath $directory -Recurse -Force }
} finally { Pop-Location }
