param([switch]$SkipBuild)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if(-not $SkipBuild) {
        dotnet build compiler -c Release --nologo -v quiet
        if($LASTEXITCODE){throw 'Compiler build failed'}
        dotnet build runtime -c Release --nologo -v quiet
        if($LASTEXITCODE){throw 'Runtime build failed'}
    }

    $name='mlir-typed-local-record-list-push-length'
    $fixture="tests/$name.ts"
    $directory='artifacts/mlir-local-record-list-push'
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    foreach($file in @('default.mlir','no-dynamic.mlir','Default.dll','NoDynamic.dll',
            'boundary.mlir','Boundary.dll','BoundaryNoDynamic.dll')) {
        Remove-Item -LiteralPath (Join-Path $directory $file) -Force -ErrorAction SilentlyContinue
    }
    $nodeDirectory=Join-Path $directory 'node'
    [IO.Directory]::CreateDirectory($nodeDirectory) | Out-Null
    Remove-Item -LiteralPath (Join-Path $nodeDirectory "$name.js") -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath (Join-Path $nodeDirectory 'mlir-typed-local-record-list-push-boundary.js') -Force -ErrorAction SilentlyContinue

    tsc.cmd $fixture --strict --target ES2022 --module commonjs --outDir $nodeDirectory
    if($LASTEXITCODE){throw 'TypeScript reference compilation failed'}
    $expected=(& node (Join-Path $nodeDirectory "$name.js")) -join "`n"
    if($LASTEXITCODE){throw 'Node failed'}

    $compiler='compiler/bin/Release/net10.0/tsnetc.dll'
    dotnet $compiler --backend mlir --emit-mlir "$directory/default.mlir" $fixture "$directory/Default.dll"
    if($LASTEXITCODE){throw 'Default MLIR compilation failed'}
    dotnet $compiler --backend mlir --no-dynamic --emit-mlir "$directory/no-dynamic.mlir" $fixture "$directory/NoDynamic.dll"
    if($LASTEXITCODE){throw 'Non-dynamic MLIR compilation failed'}

    $runtimeConfig='compiler/bin/Release/net10.0/tsnetc.runtimeconfig.json'
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
    $default=(& dotnet exec --runtimeconfig $runtimeConfig "$directory/Default.dll") -join "`n"
    if($LASTEXITCODE){throw 'Default assembly failed'}
    $noDynamic=(& dotnet exec --runtimeconfig $runtimeConfig "$directory/NoDynamic.dll") -join "`n"
    if($LASTEXITCODE){throw 'Non-dynamic assembly failed'}
    if($default -ne $expected -or $noDynamic -ne $expected){throw 'Output differs from Node'}
    if([IO.File]::ReadAllText("$directory/default.mlir") -cne [IO.File]::ReadAllText("$directory/no-dynamic.mlir")) {
        throw '--no-dynamic changed generated MLIR'
    }
    $ir=[IO.File]::ReadAllText("$directory/no-dynamic.mlir")
    if(-not $ir.Contains('tsnet.clr_record_list') -or -not $ir.Contains('tsnet.clr_list_append')) {
        throw 'Expected direct typed record-list lowering'
    }
    Write-Host "PASS typed local record-list push: $expected"

    $boundary='mlir-typed-local-record-list-push-boundary'
    $boundaryFixture="tests/$boundary.ts"
    tsc.cmd $boundaryFixture --strict --target ES2022 --module commonjs --outDir $nodeDirectory
    if($LASTEXITCODE){throw 'Boundary reference compilation failed'}
    $boundaryExpected=(& node (Join-Path $nodeDirectory "$boundary.js")) -join "`n"
    if($LASTEXITCODE){throw 'Node boundary case failed'}
    dotnet $compiler --backend mlir --emit-mlir "$directory/boundary.mlir" $boundaryFixture "$directory/Boundary.dll"
    if($LASTEXITCODE){throw 'Compatibility boundary compilation failed'}
    $boundaryActual=(& dotnet exec --runtimeconfig $runtimeConfig "$directory/Boundary.dll") -join "`n"
    if($LASTEXITCODE -or $boundaryActual -ne $boundaryExpected){throw 'Compatibility boundary differs from Node'}
    $previous=$ErrorActionPreference
    try {
        $ErrorActionPreference='Continue'
        $diagnostic=(& dotnet $compiler --backend mlir --no-dynamic $boundaryFixture "$directory/BoundaryNoDynamic.dll" 2>&1) -join "`n"
        $strictExit=$LASTEXITCODE
    } finally { $ErrorActionPreference=$previous }
    if($strictExit -eq 0){throw 'Non-dynamic mode accepted a sparse record array'}
    Write-Host "PASS dynamic boundary: $boundaryExpected"
} finally {
    Pop-Location
}
