$ErrorActionPreference = "Stop"

if (Test-Path "C:\Program Files\dotnet") {
    $env:PATH = "C:\Program Files\dotnet;$env:PATH"
}

$root = Split-Path -Parent $PSScriptRoot
$outDir = Join-Path $root "publish\CrashDoctor-win-x64"

dotnet test (Join-Path $root "CrashDoctor.sln") -c Release
if ($LASTEXITCODE -ne 0) { throw "Testes falharam (codigo $LASTEXITCODE)." }

if (Test-Path $outDir) { Remove-Item $outDir -Recurse -Force }

dotnet publish (Join-Path $root "src\CrashDoctor.App\CrashDoctor.App.csproj") `
    -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o $outDir
if ($LASTEXITCODE -ne 0) { throw "Falha no publish (codigo $LASTEXITCODE)." }

Copy-Item (Join-Path $root "rules") (Join-Path $outDir "rules") -Recurse -Force
Copy-Item (Join-Path $root "fixes") (Join-Path $outDir "fixes") -Recurse -Force

$sysFiles = Get-ChildItem $outDir -Filter "*.sys" -Recurse -ErrorAction SilentlyContinue
if ($sysFiles) {
    throw "Violacao Anti-Cheat: arquivos .sys encontrados no pacote publicado!"
}

Write-Host "Pacote portatil gerado com sucesso em: $outDir" -ForegroundColor Green
