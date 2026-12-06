param(
    [ValidateRange(1, 65535)]
    [int]$Port = 5170,
    [string]$NuGetConfig
)

$ErrorActionPreference = 'Stop'
$api = Join-Path $PSScriptRoot 'Hackathon_Wawa.Api.csproj'
$client = Join-Path $PSScriptRoot '..\Hackathon_Wawa.Client\Hackathon_Wawa.Client.csproj'
$artifacts = Join-Path $PSScriptRoot 'bin\tarcza'
$publishedClient = Join-Path $artifacts 'client'
$address = "http://localhost:$Port"
$restoreOptions = @()
$originalAppData = $env:APPDATA
if ($NuGetConfig) {
    $resolvedConfig = (Resolve-Path -LiteralPath $NuGetConfig).Path
    $restoreOptions = @('--configfile', $resolvedConfig)
    $env:APPDATA = Split-Path -Parent $resolvedConfig
}

Push-Location $PSScriptRoot
try {
    Write-Host 'Przygotowywanie frontendu i API...'
    dotnet restore $client --artifacts-path $artifacts @restoreOptions
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    dotnet publish $client --no-restore --artifacts-path $artifacts --output $publishedClient
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    dotnet restore $api --artifacts-path $artifacts @restoreOptions
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    dotnet build $api --no-restore --artifacts-path $artifacts
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    $env:APPDATA = $originalAppData
    Write-Host "Alerto uruchamia sie pod adresem $address. Zatrzymanie: Ctrl+C."
    $apiAssembly = Join-Path $artifacts 'bin\Hackathon_Wawa.Api\debug\Hackathon_Wawa.Api.dll'
    $webRoot = Join-Path $publishedClient 'wwwroot'
    dotnet $apiAssembly --environment Development --urls $address "--Pwa:WebRoot=$webRoot" --Logging:EventLog:LogLevel:Default=None
    exit $LASTEXITCODE
}
finally {
    $env:APPDATA = $originalAppData
    Pop-Location
}
