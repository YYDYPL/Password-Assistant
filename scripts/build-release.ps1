param(
    [string]$Version = "0.3.0",
    [switch]$SkipInstaller
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$publishDirectory = Join-Path $root "artifacts\publish"
$installerScript = Join-Path $root "installer\PasswordAssistant.iss"

Push-Location $root
try {
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
    dotnet test PasswordAssistant.slnx -c Release
    if ($LASTEXITCODE -ne 0) { throw "Tests failed." }

    dotnet publish src\PasswordAssistant.App\PasswordAssistant.App.csproj `
        -c Release `
        -r win-x64 `
        --self-contained true `
        -p:PublishProfile=win-x64 `
        -p:Version=$Version `
        -o $publishDirectory
    if ($LASTEXITCODE -ne 0) { throw "Publish failed." }

    if (-not $SkipInstaller) {
        $compilerCandidates = @(
            "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
            "$env:ProgramFiles(x86)\Inno Setup 6\ISCC.exe",
            "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
        )
        $compiler = $compilerCandidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
        if (-not $compiler) {
            throw "Inno Setup 6 was not found. Install it or run with -SkipInstaller."
        }

        & $compiler "/DMyAppVersion=$Version" $installerScript
        if ($LASTEXITCODE -ne 0) { throw "Installer build failed." }
    }
}
finally {
    Pop-Location
}
