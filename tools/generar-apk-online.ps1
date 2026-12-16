# Late: arranca el servidor, abre un tunel HTTPS de Cloudflare y genera la APK que apunta a el.
# Uso: doble clic en generar-apk-online.bat (con Unity cerrado y Docker Desktop abierto).
$ErrorActionPreference = 'Continue'
$repo = Split-Path -Parent $PSScriptRoot
Set-Location $repo

function Paso($t) { Write-Host ""; Write-Host "==> $t" -ForegroundColor Cyan }
function Falla($t) { Write-Host ""; Write-Host "ERROR: $t" -ForegroundColor Red; Read-Host "Pulsa Enter para cerrar"; exit 1 }

Paso "Comprobando Docker"
docker info *> $null
if ($LASTEXITCODE -ne 0) { Falla "Docker no responde. Abre Docker Desktop, espera a que diga 'Engine running' y vuelve a ejecutar." }

Paso "Comprobando que Unity esta cerrado"
if (Get-Process -Name Unity -ErrorAction SilentlyContinue) { Falla "Unity esta abierto. Cierralo (la build se hace sin editor) y vuelve a ejecutar." }

$unity = "C:\Program Files\Unity\Hub\Editor\2022.3.38f1\Editor\Unity.exe"
if (-not (Test-Path $unity)) {
    $found = Get-ChildItem "C:\Program Files\Unity\Hub\Editor" -Filter Unity.exe -Recurse -ErrorAction SilentlyContinue |
             Where-Object { $_.FullName -like "*2022.3*" } | Select-Object -First 1
    if ($found) { $unity = $found.FullName } else { Falla "No encuentro Unity 2022.3 en C:\Program Files\Unity\Hub\Editor." }
}
Write-Host "Unity: $unity"

Paso "Arrancando la API y MySQL (docker compose)"
Push-Location docker
docker compose up -d --build
if ($LASTEXITCODE -ne 0) { Pop-Location; Falla "docker compose ha fallado." }
Pop-Location

Paso "Esperando a que la API responda en http://localhost:5080/health"
$ok = $false
for ($i = 0; $i -lt 60; $i++) {
    try { if ((Invoke-WebRequest -UseBasicParsing -TimeoutSec 3 http://localhost:5080/health).StatusCode -eq 200) { $ok = $true; break } } catch {}
    Start-Sleep 2
}
if (-not $ok) { Falla "La API no responde. Mira 'docker compose logs api' en la carpeta docker." }
Write-Host "API en marcha."

Paso "Abriendo el tunel HTTPS de Cloudflare"
docker rm -f late-tunnel *> $null
docker run -d --name late-tunnel cloudflare/cloudflared:2026.10.1 tunnel --no-autoupdate --url http://host.docker.internal:5080 | Out-Null
if ($LASTEXITCODE -ne 0) { Falla "No se ha podido arrancar el contenedor del tunel." }
$url = $null
for ($i = 0; $i -lt 45; $i++) {
    $logs = (docker logs late-tunnel 2>&1) -join "`n"
    $m = [regex]::Match($logs, 'https://[a-z0-9-]+\.trycloudflare\.com')
    if ($m.Success) { $url = $m.Value; break }
    Start-Sleep 2
}
if (-not $url) { Falla "El tunel no ha dado una URL. Mira 'docker logs late-tunnel'." }
Write-Host "URL publica: $url" -ForegroundColor Green

Paso "Comprobando el servidor a traves del tunel"
$ok = $false
for ($i = 0; $i -lt 30; $i++) {
    try { if ((Invoke-WebRequest -UseBasicParsing -TimeoutSec 5 "$url/health").StatusCode -eq 200) { $ok = $true; break } } catch {}
    Start-Sleep 3
}
if ($ok) { Write-Host "El servidor responde desde internet." } else { Write-Host "Aviso: todavia no responde por el tunel (a veces tarda un minuto). Sigo con la build." -ForegroundColor Yellow }

Paso "Generando la APK (tarda unos minutos)"
$env:LATE_SERVER_URL = $url
$log = Join-Path $repo "build-android.log"
$p = Start-Process -FilePath $unity -ArgumentList @('-batchmode','-quit','-projectPath',"`"$repo\LateGame`"",'-executeMethod','Late.EditorTools.LateBuilds.BuildAndroid','-logFile',"`"$log`"") -Wait -PassThru
$apk = Join-Path $repo "LateGame\Builds\Android\Late.apk"
if ($p.ExitCode -ne 0 -or -not (Test-Path $apk)) { Falla "La build ha fallado (codigo $($p.ExitCode)). Revisa $log" }

$desk = [Environment]::GetFolderPath('Desktop')
$dest = Join-Path $desk "Late-online.apk"
Copy-Item $apk $dest -Force
"$url`r`nGenerada: $(Get-Date)" | Set-Content (Join-Path $desk "Late-online-servidor.txt")

Write-Host ""
Write-Host "LISTO" -ForegroundColor Green
Write-Host "APK: $dest"
Write-Host "Servidor: $url"
Write-Host ""
Write-Host "Pasa la APK al movil e instalala. Mientras se juega, el PC, Docker y el contenedor late-tunnel tienen que seguir encendidos."
Write-Host "Si reinicias el PC o el tunel, la URL cambia y hay que volver a ejecutar este script."
Read-Host "Pulsa Enter para cerrar"
