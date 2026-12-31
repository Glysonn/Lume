# Gera o instalador do Windows em dist\ (não precisa do GitHub Actions).
# Uso: powershell -ExecutionPolicy Bypass -File build\instalador-windows.ps1 -Versao 0.1.0
param([string]$Versao = "0.1.3")
$ErrorActionPreference = "Stop"
$raiz = Split-Path $PSScriptRoot -Parent
$publicado = Join-Path $raiz "dist\app"
$saida = Join-Path $raiz "dist\instalador"
$ferramentas = Join-Path $raiz "dist\ferramentas"

if (-not (Test-Path (Join-Path $ferramentas "vpk.exe"))) {
    dotnet tool install vpk --version 1.2.161 --tool-path $ferramentas
    if ($LASTEXITCODE -ne 0) { throw "Não consegui baixar a ferramenta do instalador." }
}
if (Test-Path $publicado) { Remove-Item -Recurse -Force $publicado }
if (Test-Path $saida) { Remove-Item -Recurse -Force $saida }

# leva o .NET junto: quem instala não precisa instalar mais nada
dotnet publish (Join-Path $raiz "src\Lume.App") -c Release -r win-x64 --self-contained -o $publicado -p:Version=$Versao -p:DebugType=none
if ($LASTEXITCODE -ne 0) { throw "A compilação falhou." }

# a pasta de instalação (LumeApp) é separada da pasta dos seus projetos (Lume)
& (Join-Path $ferramentas "vpk.exe") pack --packId LumeApp --runtime win-x64 --packTitle Lume --packAuthors Glysonn --packVersion $Versao `
    --packDir $publicado --mainExe Lume.exe --icon (Join-Path $raiz "assets\logo\lume.ico") --outputDir $saida
if ($LASTEXITCODE -ne 0) { throw "Não consegui gerar o instalador." }

Get-ChildItem $saida -Filter "*Setup.exe" | ForEach-Object { "Instalador: $($_.FullName) ($([math]::Round($_.Length / 1MB)) MB)" }
