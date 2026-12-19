param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if (-not $SkipBuild) {
        dotnet build compiler/Tsnet.Compiler.csproj -c Release --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Compiler build failed.' }
    }
    $directory = 'artifacts/mlir-mutable-record-callbacks'
    [IO.Directory]::CreateDirectory((Join-Path $root $directory)) | Out-Null
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
    $config = Join-Path $directory 'App.runtimeconfig.json'
    [IO.File]::WriteAllText((Join-Path $root $config),
        '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')

    $source = 'tests/mlir-typed-mutable-record-callback.ts'
    & tsc --strict --skipLibCheck --noEmit --target es2022 $source
    if ($LASTEXITCODE) { throw 'Mutable callback TypeScript checking failed.' }
    $expected = (& node --experimental-strip-types $source) -join "`n"
    if ($LASTEXITCODE) { throw 'Mutable callback Node execution failed.' }
    foreach ($mode in @('typed', 'default')) {
        $args = @('--backend', 'mlir', '--emit-mlir', "$directory/$mode.mlir")
        if ($mode -eq 'typed') { $args += '--no-dynamic' }
        $args += @($source, "$directory/$mode.dll")
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll @args
        if ($LASTEXITCODE) { throw "$mode mutable callback compilation failed." }
        $actual = (& dotnet exec --runtimeconfig $config "$directory/$mode.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "$mode mutable callback output differs from Node." }
    }
    if ([IO.File]::ReadAllText((Join-Path $root "$directory/typed.mlir")) -cne
        [IO.File]::ReadAllText((Join-Path $root "$directory/default.mlir"))) {
        throw 'Default and typed modes emitted different code for mutable callbacks.'
    }

    foreach ($case in @('identity', 'short-arity', 'capture')) {
        $source = "tests/mlir-mutable-record-callback-$case.ts"
        & tsc --strict --skipLibCheck --noEmit --target es2022 $source
        if ($LASTEXITCODE) { throw "$case TypeScript checking failed." }
        $expected = (& node --experimental-strip-types $source) -join "`n"
        if ($LASTEXITCODE) { throw "$case Node execution failed." }
        $ErrorActionPreference = 'Continue'
        try {
            $rejection = & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic $source "$directory/$case-typed.dll" 2>&1
            $typedExit = $LASTEXITCODE
        } finally { $ErrorActionPreference = 'Stop' }
        if ($typedExit -eq 0 -or $rejection -notmatch 'Dynamic code is disabled') {
            throw "$case should remain on the compatibility path."
        }
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir $source "$directory/$case-default.dll"
        if ($LASTEXITCODE) { throw "$case compatibility compilation failed." }
        $actual = (& dotnet exec --runtimeconfig $config "$directory/$case-default.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "$case output differs from Node." }
    }
    'Mutable callback records match Node in both modes; identity, short arity, and captures retain compatibility.'
} finally {
    Pop-Location
}
