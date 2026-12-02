<#
  Builds/WebGL klasorunu (proje kokune gore) http://localhost:8080 uzerinde sunar (yerel WebGL denemesi).
  Python varsa `python -m http.server`; yoksa PowerShell HttpListener.
  Her iki durumda .wasm icin Content-Type: application/wasm; sikistirma (Content-Encoding) YOK.
  Kullanim:  powershell -File scripts/serve-webgl.ps1 [-Root Builds/WebGL] [-Port 8080]
  Durdurmak icin Ctrl+C.
#>
param(
    [string]$Root = (Join-Path $PSScriptRoot '../Builds/WebGL'),
    [int]$Port = 8080
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $Root)) { Write-Error "Klasor yok: $Root (once WebGL derleyin)"; exit 1 }
$Root = (Resolve-Path -LiteralPath $Root).Path

# Python'un http.server'i Windows kayit defterinden MIME okur; .wasm orada eksik olabilir. Bu yuzden kucuk bir
# sarmalayici ile application/wasm acikca eklenir (python -m http.server yerine ayni sunucu sinifi).
$py = Get-Command python -ErrorAction SilentlyContinue
if ($py) {
    Write-Host "python ile sunuluyor: http://localhost:$Port ($Root)"
    $code = @"
import http.server, socketserver, functools, sys
class H(http.server.SimpleHTTPRequestHandler):
    extensions_map = {**http.server.SimpleHTTPRequestHandler.extensions_map, '.wasm': 'application/wasm', '.js': 'text/javascript', '.data': 'application/octet-stream'}
    def end_headers(self):
        self.send_header('Cache-Control', 'no-store')
        super().end_headers()
socketserver.TCPServer.allow_reuse_address = True
with socketserver.ThreadingTCPServer(('127.0.0.1', $Port), functools.partial(H, directory=r'$Root')) as s:
    s.serve_forever()
"@
    & $py.Source -I -c $code
    exit $LASTEXITCODE
}

Write-Host "HttpListener ile sunuluyor: http://localhost:$Port ($Root)"
$mime = @{
    '.html' = 'text/html; charset=utf-8'; '.js' = 'text/javascript'; '.wasm' = 'application/wasm'
    '.data' = 'application/octet-stream'; '.json' = 'application/json'; '.css' = 'text/css'
    '.png' = 'image/png'; '.jpg' = 'image/jpeg'; '.ico' = 'image/x-icon'; '.svg' = 'image/svg+xml'
}
$listener = [System.Net.HttpListener]::new()
$listener.Prefixes.Add("http://localhost:$Port/")
$listener.Start()
try {
    while ($listener.IsListening) {
        $ctx = $listener.GetContext()
        $res = $ctx.Response
        try {
            $rel = [Uri]::UnescapeDataString($ctx.Request.Url.AbsolutePath.TrimStart('/'))
            if ($rel -eq '') { $rel = 'index.html' }
            $path = [IO.Path]::GetFullPath((Join-Path $Root $rel))
            if (-not $path.StartsWith($Root, [StringComparison]::OrdinalIgnoreCase) -or -not (Test-Path -LiteralPath $path -PathType Leaf)) {
                $res.StatusCode = 404
            } else {
                $ext = [IO.Path]::GetExtension($path).ToLowerInvariant()
                $res.ContentType = if ($mime.ContainsKey($ext)) { $mime[$ext] } else { 'application/octet-stream' }
                $res.AddHeader('Cache-Control', 'no-store')
                $info = [IO.FileInfo]$path
                $res.ContentLength64 = $info.Length
                if ($ctx.Request.HttpMethod -ne 'HEAD') {
                    $fs = [IO.File]::OpenRead($path)
                    try { $fs.CopyTo($res.OutputStream) } finally { $fs.Dispose() }
                }
            }
        } catch { $res.StatusCode = 500 }
        finally { $res.Close() }
    }
} finally { $listener.Stop() }
