param([switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if (-not $SkipBuild) {
        & "$PSScriptRoot/test-mlir-bridge.ps1"
        if ($LASTEXITCODE) { throw 'MLIR bridge build failed' }
        $native = Join-Path $root 'artifacts/mlir-native/build/Release/tsnet_mlir.dll'
        dotnet build compiler -c Release --nologo -v quiet "-p:TsnetMlirNativeLibrary=$native"
        if ($LASTEXITCODE) { throw 'Compiler build failed' }
        dotnet build runtime -c Release --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Runtime build failed' }
    }

    $name = 'mlir-typed-nested-union-record-lists'
    $source = "tests/$name.ts"
    $directory = Join-Path $root "artifacts/mlir-native/$name"
    [IO.Directory]::CreateDirectory($directory) | Out-Null

    $nodeDirectory = Join-Path $directory 'node'
    tsc.cmd $source --strict --target ES2022 --module commonjs --outDir $nodeDirectory
    if ($LASTEXITCODE) { throw 'Node compilation failed' }
    $expected = (& node "$nodeDirectory/$name.js") -join "`n"
    if ($LASTEXITCODE) { throw 'Node execution failed' }

    dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic `
        --emit-mlir "$directory/typed.mlir" $source "$directory/Typed.dll"
    if ($LASTEXITCODE) { throw 'Typed-only compilation failed' }
    dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir `
        --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
    if ($LASTEXITCODE) { throw 'Default compilation failed' }

    $typed = [IO.File]::ReadAllText("$directory/typed.mlir")
    if ($typed -cne [IO.File]::ReadAllText("$directory/default.mlir")) {
        throw 'Default and typed-only compilation emitted different code'
    }
    if ($typed -notmatch '!tsnet\.clr_record_list<' -or
        [regex]::IsMatch($typed, 'func\.call @__tsnet_(?:property_get|index_get|call_function|box_(?:string|nullable|optional))\(') -or
        $typed.Contains('tsnet.make_function')) {
        throw 'Expected direct typed nested record-list loops'
    }

    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
    $runtimeConfig = '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}'
    foreach ($assembly in @('Typed', 'Default')) {
        [IO.File]::WriteAllText("$directory/$assembly.runtimeconfig.json", $runtimeConfig)
        $actual = (& dotnet "$directory/$assembly.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) {
            throw "Output differs from Node ($assembly)`nExpected:`n$expected`nActual:`n$actual"
        }
    }
} finally {
    Pop-Location
}
