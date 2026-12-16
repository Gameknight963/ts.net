param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $repoRoot 'compiler/bin/Release/net10.0/tsnetc.dll'
$runtime = Join-Path $repoRoot 'runtime/bin/Release/net10.0/Tsnet.Runtime.dll'
$appRoot = Join-Path $repoRoot 'artifacts/applications/jsdiff-screen'
$cases = @(
    @{ Name = 'line'; Config = 'tsconfig.json' },
    @{ Name = 'tokenize'; Config = 'tsconfig.json' },
    @{ Name = 'parse'; Config = 'tsconfig.json' },
    @{ Name = 'apply'; Config = 'tsconfig.json' },
    @{ Name = 'line-endings-to-unix'; Config = 'line-endings-to-unix.tsconfig.json' },
    @{ Name = 'line-endings-roundtrip'; Config = 'line-endings-roundtrip.tsconfig.json' },
    @{ Name = 'line-endings-roundtrip-reverse'; Config = 'line-endings-roundtrip-reverse.tsconfig.json' },
    @{ Name = 'stock-is-unix-single'; Config = 'stock-is-unix-single.tsconfig.json' },
    @{ Name = 'stock-is-win-single'; Config = 'stock-is-win-single.tsconfig.json' },
    @{ Name = 'stock-is-unix-array'; Config = 'stock-is-unix-array.tsconfig.json' },
    @{ Name = 'stock-is-win-array'; Config = 'stock-is-win-array.tsconfig.json' }
)
function Invoke-CapturedOutput([string]$file, [string[]]$arguments) {
    $startInfo = [Diagnostics.ProcessStartInfo]::new()
    $startInfo.FileName = $file
    $startInfo.UseShellExecute = $false
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    $quotedArguments = $arguments | ForEach-Object { '"' + $_.Replace('"', '\"') + '"' }
    $startInfo.Arguments = $quotedArguments -join ' '
    $process = [Diagnostics.Process]::Start($startInfo)
    $stdoutTask = $process.StandardOutput.ReadToEndAsync()
    $stderrTask = $process.StandardError.ReadToEndAsync()
    $process.WaitForExit()
    $stdout = $stdoutTask.GetAwaiter().GetResult()
    $stderr = $stderrTask.GetAwaiter().GetResult()
    if ($process.ExitCode -ne 0) { throw "$file failed: $stderr" }
    return $stdout
}
if (-not $SkipBuild) {
    & dotnet build (Join-Path $repoRoot 'compiler') -c Release --no-restore --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw 'The compiler build failed.' }
    & dotnet build (Join-Path $repoRoot 'runtime') -c Release --no-restore --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw 'The runtime build failed.' }
}
if (-not (Test-Path -LiteralPath $compiler)) { throw "Compiler assembly not found: $compiler" }
if (-not (Test-Path -LiteralPath $runtime)) { throw "Runtime assembly not found: $runtime" }
if (-not (Test-Path -LiteralPath (Join-Path $appRoot 'tsconfig.json'))) { throw "jsdiff project not found: $appRoot" }

$tempRoot = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-jsdiff-nondynamic-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempRoot | Out-Null
try {
    Copy-Item -LiteralPath $runtime -Destination $tempRoot
    $runtimeConfig = Join-Path $tempRoot 'runtimeconfig.json'
    [IO.File]::WriteAllText($runtimeConfig, '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
    foreach ($case in $cases) {
        $source = Join-Path $appRoot ($case.Name + '.mts')
        $config = Join-Path $appRoot $case.Config
        $nodeOutput = Join-Path $tempRoot ($case.Name + '-node')
        New-Item -ItemType Directory -Path $nodeOutput | Out-Null
        & tsc --project $config --noEmit false --outDir $nodeOutput --rootDir $appRoot
        if ($LASTEXITCODE -ne 0) { throw "TypeScript failed to prepare the Node reference for $($case.Name)." }
        $strictMlir = Join-Path $tempRoot ($case.Name + '.strict.mlir')
        $defaultMlir = Join-Path $tempRoot ($case.Name + '.default.mlir')
        $strictAssembly = Join-Path $tempRoot ($case.Name + '.strict.dll')
        $defaultAssembly = Join-Path $tempRoot ($case.Name + '.default.dll')
        & dotnet $compiler --backend mlir --project $config --no-dynamic --emit-mlir $strictMlir $source $strictAssembly
        if ($LASTEXITCODE -ne 0) { throw "$($case.Name) was rejected with --no-dynamic." }
        & dotnet $compiler --backend mlir --project $config --emit-mlir $defaultMlir $source $defaultAssembly
        if ($LASTEXITCODE -ne 0) { throw "$($case.Name) failed in default mode." }
        if ((Get-FileHash -LiteralPath $strictMlir -Algorithm SHA256).Hash -ne
            (Get-FileHash -LiteralPath $defaultMlir -Algorithm SHA256).Hash) {
            throw "$($case.Name) emitted different MLIR with --no-dynamic."
        }

        $nodeEntry = Join-Path $nodeOutput ($case.Name + '.mjs')
        $nodeOutputText = Invoke-CapturedOutput 'node' @($nodeEntry)
        $strictOutputText = Invoke-CapturedOutput 'dotnet' @('exec', '--runtimeconfig', $runtimeConfig, $strictAssembly)
        $defaultOutputText = Invoke-CapturedOutput 'dotnet' @('exec', '--runtimeconfig', $runtimeConfig, $defaultAssembly)
        # Node writes LF while Console.WriteLine uses CRLF; the exact data checks below encode CR as character codes.
        $nodeOutputText = $nodeOutputText.Replace("`r`n", "`n")
        $strictOutputText = $strictOutputText.Replace("`r`n", "`n")
        $defaultOutputText = $defaultOutputText.Replace("`r`n", "`n")
        if ($strictOutputText -cne $nodeOutputText -or $defaultOutputText -cne $nodeOutputText) {
            $show = { param($text) $text.Replace("`r", '<CR>').Replace("`n", '<LF>') }
            throw "$($case.Name) output differed: Node=$(& $show $nodeOutputText), strict=$(& $show $strictOutputText), default=$(& $show $defaultOutputText)"
        }
        Write-Output "jsdiff $($case.Name): Node output and paired MLIR match"
    }

    $exactSource = Join-Path $repoRoot 'tests/jsdiff-line-endings.mts'
    $exactConfig = Join-Path $repoRoot 'tests/jsdiff-line-endings.tsconfig.json'
    $exactNodeOutput = Join-Path $tempRoot 'line-endings-exact-node'
    New-Item -ItemType Directory -Path $exactNodeOutput | Out-Null
    & tsc --project $exactConfig --noEmit false --outDir $exactNodeOutput --rootDir $repoRoot
    if ($LASTEXITCODE -ne 0) { throw 'TypeScript failed to prepare the line-ending conversion reference.' }
    $exactStrictMlir = Join-Path $tempRoot 'line-endings-exact.strict.mlir'
    $exactDefaultMlir = Join-Path $tempRoot 'line-endings-exact.default.mlir'
    $exactStrictAssembly = Join-Path $tempRoot 'line-endings-exact.strict.dll'
    $exactDefaultAssembly = Join-Path $tempRoot 'line-endings-exact.default.dll'
    & dotnet $compiler --backend mlir --project $exactConfig --no-dynamic --emit-mlir $exactStrictMlir $exactSource $exactStrictAssembly
    if ($LASTEXITCODE -ne 0) { throw 'Exact line-ending conversion was rejected with --no-dynamic.' }
    & dotnet $compiler --backend mlir --project $exactConfig --emit-mlir $exactDefaultMlir $exactSource $exactDefaultAssembly
    if ($LASTEXITCODE -ne 0) { throw 'Exact line-ending conversion failed in default mode.' }
    if ((Get-FileHash -LiteralPath $exactStrictMlir -Algorithm SHA256).Hash -ne
        (Get-FileHash -LiteralPath $exactDefaultMlir -Algorithm SHA256).Hash) {
        throw 'Exact line-ending conversion emitted different MLIR with --no-dynamic.'
    }
    $exactNodeEntry = Join-Path $exactNodeOutput 'tests/jsdiff-line-endings.mjs'
    $exactNodeOutputText = (Invoke-CapturedOutput 'node' @($exactNodeEntry)).Replace("`r`n", "`n")
    $exactStrictOutput = (Invoke-CapturedOutput 'dotnet' @('exec', '--runtimeconfig', $runtimeConfig, $exactStrictAssembly)).Replace("`r`n", "`n")
    $exactDefaultOutput = (Invoke-CapturedOutput 'dotnet' @('exec', '--runtimeconfig', $runtimeConfig, $exactDefaultAssembly)).Replace("`r`n", "`n")
    if ($exactStrictOutput -cne $exactNodeOutputText -or $exactDefaultOutput -cne $exactNodeOutputText) {
        throw 'Exact line-ending conversion differed between Node, --no-dynamic, and default mode.'
    }
    Write-Output 'jsdiff line-ending conversions: exact JSON output and paired MLIR match'
}
finally {
    $resolvedTemp = [IO.Path]::GetFullPath($tempRoot)
    $resolvedParent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if ($resolvedTemp.StartsWith($resolvedParent, [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $resolvedTemp -Recurse -Force
    }
}
