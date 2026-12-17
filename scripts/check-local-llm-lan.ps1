[CmdletBinding()]
param([string]$RelayPhone, [string]$LocalAddress)
$ErrorActionPreference='Stop'
$wifi = @(Get-NetAdapter | Where-Object { $_.PhysicalMediaType -match '802.11|Wireless' -or $_.Name -match 'WLAN|Wi-Fi|无线' } | Select-Object -ExpandProperty ifIndex)
$ips = @(Get-NetIPAddress -AddressFamily IPv4 | Where-Object {
    $_.AddressState -eq 'Preferred' -and $_.IPAddress -match '^(10\.|192\.168\.|172\.(1[6-9]|2[0-9]|3[01])\.)'
})
if (!@($ips | Where-Object { $_.InterfaceIndex -in $wifi }).Count) { Write-Output 'Wi-Fi 无可用的私网 IPv4，也可用连接同一路由器的有线网卡。' }
foreach ($addr in $ips) {
    $kind = if ($addr.InterfaceIndex -in $wifi) {'Wi-Fi'} else {'LAN'}
    $profile = (Get-NetConnectionProfile -InterfaceIndex $addr.InterfaceIndex -ErrorAction SilentlyContinue).NetworkCategory
    Write-Output "$kind $($addr.InterfaceAlias) [$profile] http://$($addr.IPAddress):8081/v1"
}
$binds = @(Get-NetTCPConnection -State Listen -LocalPort 8081 -ErrorAction SilentlyContinue | Select-Object -ExpandProperty LocalAddress)
if ($binds -contains '0.0.0.0') { Write-Output '8081 监听全部 IPv4，请限制访问来源。' }
elseif (!$binds.Count) { Write-Output '8081 尚未监听，请启动 Strata。' }
else { Write-Output "8081 监听 $($binds -join ', ')。仅 127.0.0.1 时手机无法直连，可在可信网络临时使用 -RelayPhone 手机IP -LocalAddress 电脑IP。" }
Write-Output '如确有需要，仅在可信专用网络以管理员身份执行以下命令。本脚本不会修改防火墙。'
Write-Output "New-NetFirewallRule -DisplayName 'Strata LAN 8081' -Direction Inbound -Action Allow -Protocol TCP -LocalPort 8081 -Profile Private -RemoteAddress LocalSubnet"
if (!$RelayPhone) { return }
if ($LocalAddress -notin $ips.IPAddress -or $binds -notcontains '127.0.0.1' -or $binds -contains '0.0.0.0') { throw '请检查本机私网 IP 和 Strata 回环监听。' }
$proxy = @"
import http.client, http.server, ipaddress, sys
host,peer = sys.argv[1:]
ip=ipaddress.IPv4Address(peer)
if not ip.is_private or ip.is_loopback or ip.is_unspecified: raise ValueError("Invalid phone IPv4")
class Local(http.server.ThreadingHTTPServer):
    def verify_request(self, request, address):
        request.settimeout(35)
        return address[0] == peer
class Handler(http.server.BaseHTTPRequestHandler):
    def log_message(self, *args): pass
    def do_GET(self): self.proxy("/v1/models")
    def do_POST(self): self.proxy("/v1/chat/completions")
    def proxy(self, expected):
        if self.path != expected or self.headers.get("Authorization") or self.headers.get("Transfer-Encoding"):
            return self.send_error(403)
        n=self.headers.get("Content-Length","0")
        if not n.isdigit() or len(n)>7 or int(n)>524288: return self.send_error(413)
        upstream=http.client.HTTPConnection("127.0.0.1",8081,timeout=32)
        try:
            upstream.request(self.command,expected,self.rfile.read(int(n)),{"Content-Type":"application/json"})
            r=upstream.getresponse()
            data=r.read(262145)
            if len(data)>262144: return self.send_error(502)
            self.send_response(r.status)
            self.send_header("Content-Type","application/json")
            self.send_header("Content-Length",str(len(data)))
            self.end_headers()
            self.wfile.write(data)
            print(self.command,expected,r.status,flush=True)
        except (OSError,http.client.HTTPException): self.send_error(502)
        finally: upstream.close()
with Local((host,8081),Handler) as server:
    print("Phone-only relay active. Ctrl+C to stop.",flush=True)
    try: server.serve_forever()
    except KeyboardInterrupt: pass
"@
$proxy | python -u - $LocalAddress $RelayPhone
if ($LASTEXITCODE) { throw '临时转发已退出，请检查 Python 3 及端口占用。' }
