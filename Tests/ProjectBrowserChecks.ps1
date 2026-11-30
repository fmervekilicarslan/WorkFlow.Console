[CmdletBinding()]
param([Parameter(Mandatory)][string]$BaseUrl, [Parameter(Mandatory)][Guid]$ProjectId, [Parameter(Mandatory)][Guid]$TaskId, [Parameter(Mandatory)][Guid]$OtherTaskId)
$ErrorActionPreference = 'Stop'
if ($BaseUrl -notmatch '^https://127\.0\.0\.1:\d+$' -or $env:WORKFLOW_BROWSER_CERT_SPKI -notmatch '^[A-Za-z0-9+/]{43}=$' -or [string]::IsNullOrWhiteSpace($env:WORKFLOW_BROWSER_COOKIE)) { throw 'A pinned isolated HTTPS server and real authenticated test cookie are required.' }
$chromePath = 'C:\Program Files\Google\Chrome\Application\chrome.exe'
if (-not (Test-Path -LiteralPath $chromePath)) { throw 'Chrome is required for optional browser checks.' }
$probe = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
$probe.Start(); $debugPort = $probe.LocalEndpoint.Port; $probe.Stop()
$profile = Join-Path ([IO.Path]::GetTempPath()) ('workflow-projects-' + [Guid]::NewGuid().ToString('N'))
$chrome = Start-Process $chromePath -WindowStyle Hidden -PassThru -ArgumentList @('--headless=new', "--ignore-certificate-errors-spki-list=$env:WORKFLOW_BROWSER_CERT_SPKI", '--remote-debugging-address=127.0.0.1', "--remote-debugging-port=$debugPort", "--user-data-dir=$profile", '--no-first-run', '--no-default-browser-check', 'about:blank')
$socket = [Net.WebSockets.ClientWebSocket]::new()
$script:messageId = 0
$script:passed = 0
function Cdp($method, $parameters) {
    $timeout = [Threading.CancellationTokenSource]::new(15000)
    $script:messageId++; $id = $script:messageId
    $bytes = [Text.Encoding]::UTF8.GetBytes((@{id=$id;method=$method;params=$parameters} | ConvertTo-Json -Depth 30 -Compress))
    $socket.SendAsync([ArraySegment[byte]]::new($bytes),[Net.WebSockets.WebSocketMessageType]::Text,$true,$timeout.Token).GetAwaiter().GetResult() | Out-Null
    do {
        $stream = [IO.MemoryStream]::new()
        do { $buffer=New-Object byte[] 65536; $received=$socket.ReceiveAsync([ArraySegment[byte]]::new($buffer),$timeout.Token).GetAwaiter().GetResult();$stream.Write($buffer,0,$received.Count) } while(-not $received.EndOfMessage)
        $reply = [Text.Encoding]::UTF8.GetString($stream.ToArray()) | ConvertFrom-Json
        $stream.Dispose()
    } while($reply.id -ne $id)
    $timeout.Dispose()
    if ($reply.error) { throw ('CDP failed: ' + $method) }
    return $reply.result
}
function Eval($expression) {
    $r = Cdp 'Runtime.evaluate' @{expression=$expression;returnByValue=$true;awaitPromise=$true}
    if ($r.exceptionDetails) { throw ('Browser evaluation failed: ' + $r.exceptionDetails.text + ' ' + $r.exceptionDetails.exception.description) }
    return $r.result.value
}
function OpenPage($path) {
    Cdp 'Page.navigate' @{url=($BaseUrl + $path)} | Out-Null
    Start-Sleep -Milliseconds 150
    Eval 'new Promise(resolve=>{function wait(){if(document.readyState==="complete"&&document.querySelector("main"))document.fonts.ready.then(()=>resolve(true));else setTimeout(wait,30)}wait()})' | Out-Null
    Eval ('window.qaTaskId="' + $TaskId + '";window.qaCard=()=>document.querySelector(`[data-board-card][data-task-id="${window.qaTaskId}"]`);') | Out-Null
}
function ClickView($view) {
    Eval ('document.querySelector("[data-task-view=' + $view + ']").click()') | Out-Null
    Start-Sleep -Milliseconds 250
    Eval 'new Promise(resolve=>{function wait(){if(document.readyState==="complete"&&document.querySelector("main"))resolve(true);else setTimeout(wait,30)}wait()})' | Out-Null
    Eval ('window.qaTaskId="' + $TaskId + '";window.qaCard=()=>document.querySelector(`[data-board-card][data-task-id="${window.qaTaskId}"]`);') | Out-Null
}
function Check($ok, $label) {
    if (-not $ok) { throw ('FAIL: ' + $label) }
    $script:passed++; Write-Output ('PASS: Browser ' + $label)
}
try {
    for($i=0;$i -lt 30;$i++) {
        try { $targets=Invoke-RestMethod "http://127.0.0.1:$debugPort/json/list" -TimeoutSec 1; break } catch { Start-Sleep -Milliseconds 100 }
    }
    $page=$targets | Where-Object type -eq 'page' | Select-Object -First 1
    $socket.ConnectAsync([Uri]$page.webSocketDebuggerUrl,[Threading.CancellationToken]::None).GetAwaiter().GetResult() | Out-Null
    Cdp 'Page.enable' @{} | Out-Null
    Cdp 'Network.enable' @{} | Out-Null
    $cookieResult = Cdp 'Network.setCookie' @{name='.WorkFlow.Identity';value=$env:WORKFLOW_BROWSER_COOKIE;url=$BaseUrl;secure=$true;httpOnly=$true;sameSite='Lax'}
    if (-not $cookieResult.success) { throw 'Authenticated HTTPS browser cookie was rejected.' }
    foreach($width in @(1440,768,390,320)) {
        Cdp 'Emulation.setDeviceMetricsOverride' @{width=$width;height=900;deviceScaleFactor=1;mobile=$false} | Out-Null
        foreach($theme in @('light','dark')) {
            OpenPage ('/Tasks?view=list&projectId=' + $ProjectId)
            Eval ('document.querySelector(`[data-theme-choice="' + $theme + '"]`).click()') | Out-Null
            Check (Eval 'document.documentElement.scrollWidth<=innerWidth') "scoped task list fits $width px $theme"
            Check (Eval ('!!document.querySelector(`[data-list-task="' + $TaskId + '"]`)&&!document.querySelector(`[data-list-task="' + $OtherTaskId + '"]`)')) "task list excludes another project at $width px $theme"
            Check (Eval ('[...document.querySelectorAll("[data-task-view]")].every(a=>new URL(a.href).searchParams.get("projectId")==="' + $ProjectId + '")')) "list and board links preserve selected project at $width px $theme"
            Eval 'document.querySelector("[data-task-view=board]").click()' | Out-Null
            Start-Sleep -Milliseconds 250
            Check (Eval ('new URL(location.href).searchParams.get("projectId")==="' + $ProjectId + '"&&!!document.querySelector(`[data-board-card][data-task-id="' + $TaskId + '"]`)&&!document.querySelector(`[data-board-card][data-task-id="' + $OtherTaskId + '"]`)')) "board navigation retains project scope at $width px $theme"
            OpenPage ('/Calendar?view=month&date=2028-02-29&projectId=' + $ProjectId)
            Check (Eval 'document.documentElement.scrollWidth<=innerWidth') "scoped calendar contains page overflow at $width px $theme"
            Check (Eval ('document.querySelectorAll("[data-calendar-choice]").length===3&&[...document.querySelectorAll("[data-calendar-choice]")].every(a=>new URL(a.href).searchParams.get("projectId")==="' + $ProjectId + '")')) "calendar view links preserve project at $width px $theme"
            OpenPage ('/Projects/Details/' + $ProjectId)
            Check (Eval 'document.documentElement.scrollWidth<=innerWidth&&!!document.querySelector("main h1")') "project details fits $width px $theme"
            Check (Eval ('[...document.querySelectorAll("main a[href]")].filter(a=>["/Tasks","/Calendar"].includes(new URL(a.href).pathname)).every(a=>new URL(a.href).searchParams.get("projectId")==="' + $ProjectId + '")')) "project detail task links retain scope at $width px $theme"
            OpenPage '/Projects'
            Check (Eval 'document.documentElement.scrollWidth<=innerWidth&&!!document.querySelector("main h1")') "projects overview fits $width px $theme"
            OpenPage '/Projects/Create'
            Check (Eval 'document.documentElement.scrollWidth<=innerWidth&&!!document.querySelector("input[name=Name]")&&!!document.querySelector("input[name=Code]")&&!!document.querySelector("input[name=Color]")') "project form remains usable at $width px $theme"
        }
    }
    Write-Output "$script:passed project browser checks passed. Real Chrome DOM and navigation; viewport emulation."
} finally {
    $socket.Dispose()
    if (-not $chrome.HasExited) { Stop-Process -Id $chrome.Id -ErrorAction SilentlyContinue }
}
