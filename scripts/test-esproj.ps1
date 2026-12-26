param([switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    if (!$SkipBuild) {
        foreach ($project in 'compiler', 'runtime') {
            dotnet build $project -c Release -v:q
            if ($LASTEXITCODE) { throw "Failed to build $project" }
        }
    }

    # Keep intentionally broken source out of the example and exercise paths with spaces.
    $directory = 'artifacts/esproj test'
    [IO.Directory]::CreateDirectory((Join-Path $PWD $directory)) | Out-Null
    Copy-Item examples/jsx/Article.esproj, examples/jsx/tsconfig.json, examples/jsx/article.tsx $directory -Force
    $project = "$directory/Article.esproj"
    $output = "$directory/bin/Release/net10.0"
    dotnet build $project -c Release -v:q
    if ($LASTEXITCODE) { throw 'JSX project failed to build' }
    $html = & dotnet run --project $project -c Release --no-build
    if ($LASTEXITCODE -or $html -cne '<article><h1>Fish &amp; Chips</h1><p>Ready in 10 minutes</p></article>') {
        throw "Unexpected JSX output: $html"
    }
    $debugHtml = & dotnet run --project $project -c Debug --no-restore
    if ($LASTEXITCODE -or $debugHtml -cne $html) { throw "Unexpected Debug output: $debugHtml" }

    Set-Content "$directory/article.tsx" 'const n: number = "bad";'
    $diagnostics = (& dotnet build $project -c Release --no-restore -v:q) -join "`n"
    if (!$LASTEXITCODE -or $diagnostics -notmatch '(?m)^article\.tsx\(1,7\): error TS2322:') {
        throw "Missing MSBuild source diagnostic: $diagnostics"
    }

    Set-Content "$directory/article.tsx" 'const n: number = 42; console.log(n);'
    dotnet build $project -c Release --no-restore -p:TsnetNoDynamic=true -v:q
    if ($LASTEXITCODE) { throw 'Typed build failed' }
    $answer = & dotnet "$output/Article.dll"
    if ($LASTEXITCODE -or $answer -cne '42') { throw "Stale project output: $answer" }
    dotnet clean $project -c Release -v:q
    if ($LASTEXITCODE) { throw 'Clean failed' }
    foreach ($file in 'Article.dll', 'Article.runtimeconfig.json', 'Tsnet.Runtime.dll') {
        if (Test-Path "$output/$file") { throw "Clean left $file behind" }
    }
} finally {
    Pop-Location
}
