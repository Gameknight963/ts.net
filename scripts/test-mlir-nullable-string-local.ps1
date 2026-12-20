param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $repo 'compiler/bin/Release/net10.0/tsnetc.dll'
$runtime = Join-Path $repo 'runtime/bin/Release/net10.0/Tsnet.Runtime.dll'
$runtimeConfig = Join-Path $repo 'compiler/bin/Release/net10.0/tsnetc.runtimeconfig.json'

if (-not $SkipBuild) {
    & dotnet build (Join-Path $repo 'compiler/Tsnet.Compiler.csproj') -c Release --no-restore -v quiet
    if ($LASTEXITCODE -ne 0) { throw 'Compiler build failed' }
}

$tempRoot = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-nullable-string-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempRoot | Out-Null
try {
    Copy-Item -LiteralPath $runtime -Destination $tempRoot
    foreach ($name in @('mlir-nullable-string-local', 'mlir-nullable-string-local-unsafe',
            'mlir-nullable-string-local-stale-guard', 'mlir-nullable-string-local-undefined')) {
        $source = Join-Path $repo ('tests/' + $name + '.ts')
        $nodeDir = Join-Path $tempRoot 'node'
        & tsc --strict --target ES2022 --skipLibCheck --rootDir (Join-Path $repo 'tests') --outDir $nodeDir $source
        if ($LASTEXITCODE -ne 0) { throw "TypeScript check failed for $name" }
        $nodeOutput = & node (Join-Path $nodeDir ($name + '.js'))
        if ($LASTEXITCODE -ne 0) { throw "Node failed for $name" }
        $strictDll = Join-Path $tempRoot ($name + '.strict.dll')
        $strictMlir = Join-Path $tempRoot ($name + '.strict.mlir')
        $ErrorActionPreference = 'Continue'
        $strictMessage = & dotnet $compiler --backend mlir --no-dynamic --emit-mlir $strictMlir $source $strictDll 2>&1
        $strictStatus = $LASTEXITCODE
        $ErrorActionPreference = 'Stop'
        $accepted = $name -in @('mlir-nullable-string-local', 'mlir-nullable-string-local-undefined')
        if ($accepted) {
            if ($strictStatus -ne 0) { throw "Typed compilation failed for $name`: $strictMessage" }
            $strictOutput = & dotnet exec --runtimeconfig $runtimeConfig $strictDll
            if ($LASTEXITCODE -ne 0) { throw "Typed executable failed for $name" }
            if (($strictOutput -join "`n") -ne ($nodeOutput -join "`n")) {
                throw "Typed output differs from Node for $name"
            }
        } elseif ($strictStatus -eq 0) {
            throw "Unproved input unexpectedly used typed compilation: $name"
        }
        $defaultDll = Join-Path $tempRoot ($name + '.default.dll')
        $defaultMlir = Join-Path $tempRoot ($name + '.default.mlir')
        & dotnet $compiler --backend mlir --emit-mlir $defaultMlir $source $defaultDll
        if ($LASTEXITCODE -ne 0) { throw "Default compilation failed for $name" }
        $defaultOutput = & dotnet exec --runtimeconfig $runtimeConfig $defaultDll
        if ($LASTEXITCODE -ne 0) { throw "Default executable failed for $name" }
        if (($defaultOutput -join "`n") -ne ($nodeOutput -join "`n")) {
            throw "Default output differs from Node for $name"
        }
        if ($accepted -and
            [IO.File]::ReadAllText($strictMlir) -cne [IO.File]::ReadAllText($defaultMlir)) {
            throw 'Default and --no-dynamic emitted different typed code'
        }
        Write-Output "$name passed"
    }
} finally {
    $resolved = [IO.Path]::GetFullPath($tempRoot)
    $temporary = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
    if (-not $resolved.StartsWith($temporary, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to remove path outside temporary directory: $resolved"
    }
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
