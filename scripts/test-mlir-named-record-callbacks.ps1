param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if (-not $SkipBuild) {
        dotnet build compiler/Tsnet.Compiler.csproj -c Release --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Compiler build failed.' }
    }
    $directory = 'artifacts/mlir-named-record-callbacks'
    [IO.Directory]::CreateDirectory((Join-Path $root $directory)) | Out-Null
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
    $config = Join-Path $directory 'App.runtimeconfig.json'
    [IO.File]::WriteAllText((Join-Path $root $config),
        '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')

    $source = 'tests/mlir-typed-named-record-callback.ts'
    & tsc --strict --skipLibCheck --noEmit --target es2022 $source
    if ($LASTEXITCODE) { throw 'Named callback TypeScript checking failed.' }
    $expected = (& node --experimental-strip-types $source) -join "`n"
    if ($LASTEXITCODE) { throw 'Named callback Node execution failed.' }
    foreach ($mode in @('typed', 'default')) {
        $args = @('--backend', 'mlir', '--emit-mlir', "$directory/$mode.mlir")
        if ($mode -eq 'typed') { $args += '--no-dynamic' }
        $args += @($source, "$directory/$mode.dll")
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll @args
        if ($LASTEXITCODE) { throw "$mode named callback compilation failed." }
        $actual = (& dotnet exec --runtimeconfig $config "$directory/$mode.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "$mode named callback output differs from Node." }
    }
    if ([IO.File]::ReadAllText((Join-Path $root "$directory/typed.mlir")) -cne
        [IO.File]::ReadAllText((Join-Path $root "$directory/default.mlir"))) {
        throw 'Default and typed modes emitted different code for named callbacks.'
    }

    $source = 'tests/mlir-named-record-callback-identity.ts'
    & tsc --strict --skipLibCheck --noEmit --target es2022 $source
    if ($LASTEXITCODE) { throw 'Callback identity TypeScript checking failed.' }
    $expected = (& node --experimental-strip-types $source) -join "`n"
    if ($LASTEXITCODE) { throw 'Callback identity Node execution failed.' }
    $ErrorActionPreference = 'Continue'
    try {
        $rejection = & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic $source "$directory/identity-typed.dll" 2>&1
        $typedExit = $LASTEXITCODE
    } finally { $ErrorActionPreference = 'Stop' }
    if ($typedExit -eq 0 -or $rejection -notmatch 'Dynamic code is disabled') {
        throw 'Callback identity should remain on the compatibility path.'
    }
    & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir $source "$directory/identity-default.dll"
    if ($LASTEXITCODE) { throw 'Callback identity compatibility compilation failed.' }
    $actual = (& dotnet exec --runtimeconfig $config "$directory/identity-default.dll") -join "`n"
    if ($LASTEXITCODE -or $actual -cne $expected) { throw 'Callback identity output differs from Node.' }
    'Named callback records match Node in both modes; identity retains compatibility behavior.'
} finally {
    Pop-Location
}
