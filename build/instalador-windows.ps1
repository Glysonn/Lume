# Gera o instalador do Windows em dist\instalador (não precisa do GitHub Actions).
# Uso: powershell -ExecutionPolicy Bypass -File build\instalador-windows.ps1 -Versao 0.2.0
param([string]$Versao = "0.2.0")
$ErrorActionPreference = "Stop"
$raiz = Split-Path $PSScriptRoot -Parent
$publicado = Join-Path $raiz "dist\app"
$saida = Join-Path $raiz "dist\instalador"
$inno = Join-Path $raiz "dist\ferramentas\inno"

# Inno Setup oficial, só dentro de dist\ (nada é instalado no sistema)
if (-not (Test-Path (Join-Path $inno "ISCC.exe"))) {
    $pacote = Join-Path $raiz "dist\download\innosetup-7.1.1-x64.exe"
    New-Item -ItemType Directory -Force (Split-Path $pacote) | Out-Null
    Invoke-WebRequest "https://github.com/jrsoftware/issrc/releases/download/is-7_1_1/innosetup-7.1.1-x64.exe" -OutFile $pacote -UseBasicParsing
    $assinatura = Get-AuthenticodeSignature $pacote
    if ($assinatura.Status -ne "Valid") { throw "A assinatura do Inno Setup não confere: $($assinatura.Status)" }
    Start-Process $pacote -ArgumentList "/PORTABLE=1", "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/CURRENTUSER", "/NOICONS", "/DIR=`"$inno`"" -Wait
    if (-not (Test-Path (Join-Path $inno "ISCC.exe"))) { throw "Não consegui preparar o Inno Setup." }
}
if (Test-Path $publicado) { Remove-Item -Recurse -Force $publicado }
if (Test-Path $saida) { Remove-Item -Recurse -Force $saida }

# leva o .NET junto: quem instala não precisa instalar mais nada
dotnet publish (Join-Path $raiz "src\Lume.App") -c Release -r win-x64 --self-contained -o $publicado -p:Version=$Versao -p:DebugType=none
if ($LASTEXITCODE -ne 0) { throw "A compilação falhou." }

# logo no canto das telas do assistente
Add-Type -AssemblyName System.Drawing
# o .ico guarda as imagens grandes em PNG, que o System.Drawing só lê extraindo à mão
$bytes = [IO.File]::ReadAllBytes((Join-Path $raiz "assets\logo\lume.ico"))
$maior = 0..([BitConverter]::ToUInt16($bytes, 4) - 1) | ForEach-Object { 6 + 16 * $_ } | Sort-Object { [BitConverter]::ToInt32($bytes, $_ + 8) } -Descending | Select-Object -First 1
$icone = [System.Drawing.Image]::FromStream((New-Object IO.MemoryStream($bytes, [BitConverter]::ToInt32($bytes, $maior + 12), [BitConverter]::ToInt32($bytes, $maior + 8))))
$imagem = New-Object System.Drawing.Bitmap 110, 116
$desenho = [System.Drawing.Graphics]::FromImage($imagem)
$desenho.Clear([System.Drawing.Color]::White)
$desenho.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$desenho.DrawImage($icone, 7, 10, 96, 96)
$imagem.Save((Join-Path $raiz "dist\logo-instalador.bmp"), [System.Drawing.Imaging.ImageFormat]::Bmp)
$desenho.Dispose(); $imagem.Dispose()

& (Join-Path $inno "ISCC.exe") /Qp "/DVersao=$Versao" (Join-Path $PSScriptRoot "lume.iss")
if ($LASTEXITCODE -ne 0) { throw "Não consegui gerar o instalador." }

Get-ChildItem $saida -Filter "*.exe" | ForEach-Object { "Instalador: $($_.FullName) ($([math]::Round($_.Length / 1MB)) MB)" }
