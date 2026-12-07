# Inicie a demonstracao a partir da raiz do repositorio.
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$raiz = $PSScriptRoot
$instalacao = Join-Path $env:LOCALAPPDATA 'GRAMB-Demonstracao'
$dados = Join-Path $instalacao 'data'
$postgres = Join-Path $instalacao 'package/native/bin/postgres.exe'
$configuracao = Join-Path $instalacao 'configuracao.psd1'
$publicacao = Join-Path $raiz 'TestResults/revisao-final-api'
$web = Join-Path $raiz 'web'
$apiUrl = 'http://127.0.0.1:5080'
$webUrl = 'http://127.0.0.1:5173'

function Buscar-Ouvinte([int]$porta) {
    $linhas = netstat -ano -p tcp
    foreach ($linha in $linhas) {
        if ($linha -match "^\s*TCP\s+\S+:$porta\s+\S+\s+LISTENING\s+(\d+)\s*$") {
            [int]$Matches[1]
        }
    }
}

function Confirmar-Ouvinte([int]$porta, [int]$processo) {
    $ouvintes = @(Buscar-Ouvinte $porta)
    if ($ouvintes.Count -gt 0 -and ($ouvintes.Count -ne 1 -or $ouvintes[0] -ne $processo)) {
        throw "A porta $porta esta ocupada por outro processo. Nenhum processo foi encerrado."
    }
}

function Consultar-Http([string]$url) {
    $pedido = [Net.WebRequest]::CreateHttp($url)
    $pedido.Proxy = $null
    $pedido.Timeout = 1500
    $pedido.AllowAutoRedirect = $false
    try {
        $resposta = $pedido.GetResponse()
    } catch [Net.WebException] {
        $resposta = $_.Exception.Response
        if (!$resposta) { return }
    }
    try {
        $leitor = [IO.StreamReader]::new($resposta.GetResponseStream())
        try {
            [pscustomobject]@{ Codigo = [int]$resposta.StatusCode; Corpo = $leitor.ReadToEnd() }
        } finally { $leitor.Dispose() }
    } finally { $resposta.Dispose() }
}

function Aguardar([string]$servico, [scriptblock]$pronto, $processo = $null, [int]$segundos = 45) {
    $limite = [DateTime]::UtcNow.AddSeconds($segundos)
    do {
        if (& $pronto) { return }
        if ($processo -and $processo.HasExited) {
            throw "$servico terminou ao iniciar. Consulte os logs em $instalacao."
        }
        Start-Sleep -Milliseconds 300
    } while ([DateTime]::UtcNow -lt $limite)
    throw "$servico nao ficou disponivel. Consulte os logs em $instalacao."
}

function Iniciar-Processo([string]$nome, [string]$executavel, [string]$argumentos, [string]$diretorio) {
    Start-Process -FilePath $executavel -ArgumentList $argumentos -WorkingDirectory $diretorio -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $instalacao "$nome.out") `
        -RedirectStandardError (Join-Path $instalacao "$nome.err")
}

$mutex = [Threading.Mutex]::new($false, 'Local\GRAMB-Demonstracao-55432-5080-5173')
$travado = $false
try {
    try { $travado = $mutex.WaitOne(0) }
    catch [Threading.AbandonedMutexException] { $travado = $true }
    if (!$travado) { throw 'Ja existe uma inicializacao do GRAMB em andamento.' }

    $arquivos = @($postgres, "$dados/PG_VERSION", "$dados/global/pg_control", $configuracao,
        "$publicacao/Gramb.Api.dll", "$web/dist/index.html", "$web/node_modules/vite/bin/vite.js")
    foreach ($arquivo in $arquivos) {
        if (!(Test-Path -LiteralPath $arquivo -PathType Leaf)) { throw "Arquivo local ausente: $arquivo" }
    }
    if ((Get-Content -LiteralPath "$dados/PG_VERSION" -Raw).Trim() -ne '16') {
        throw 'O diretorio configurado nao corresponde ao cluster PostgreSQL 16 da demonstracao.'
    }
    $local = Import-PowerShellDataFile -LiteralPath $configuracao
    if ([string]$local['GRAMB_DEMO_PASSWORD'] -eq '' -or
        ([string]$local['GRAMB_DEMO_PASSWORD']).Length -lt 12 -or
        [Text.Encoding]::UTF8.GetByteCount([string]$local['GRAMB_JWT_KEY']) -lt 32) {
        throw "Confira a senha de demonstracao e a chave JWT em $configuracao."
    }
    $dotnet = (Get-Command dotnet.exe -CommandType Application).Source
    $node = (Get-Command node.exe -CommandType Application).Source

    $pg = $null
    $pidArquivo = Join-Path $dados 'postmaster.pid'
    $pidExistente = if (Test-Path -LiteralPath $pidArquivo) {
        Get-Content -LiteralPath $pidArquivo -TotalCount 1 -ErrorAction SilentlyContinue
    }
    if ($pidExistente -match '^\d+$') {
        $candidato = Get-Process -Id ([int]$pidExistente) -ErrorAction SilentlyContinue
        if ($candidato -and $candidato.ProcessName -eq 'postgres') { $pg = $candidato }
    }
    $portaPg = @(Buscar-Ouvinte 55432)
    if ($portaPg.Count -eq 0 -and !$pg) {
        $pg = Iniciar-Processo 'postgres' $postgres "-D `"$dados`" -h 127.0.0.1 -p 55432" $instalacao
    }
    Aguardar 'PostgreSQL' {
        if (!(Test-Path -LiteralPath $pidArquivo)) { return $false }
        $linhas = @(Get-Content -LiteralPath $pidArquivo -ErrorAction SilentlyContinue)
        if ($linhas.Count -lt 8) { return $false }
        if ($linhas[3] -ne '55432') { throw 'O cluster existente esta configurado para outra porta.' }
        Confirmar-Ouvinte 55432 ([int]$linhas[0])
        return ($linhas[7].Trim() -eq 'ready' -and @(Buscar-Ouvinte 55432).Count -eq 1)
    } $pg 180
    Write-Host 'PostgreSQL disponivel na porta 55432.'

    $api = $null
    $portaApi = @(Buscar-Ouvinte 5080)
    if ($portaApi.Count -eq 0) {
        $variaveis = @{
            ASPNETCORE_ENVIRONMENT = 'Development'
            ConnectionStrings__Gramb = 'Host=127.0.0.1;Port=55432;Database=gramb_apresentacao;Username=postgres'
            GRAMB_DEMO_PASSWORD = $local['GRAMB_DEMO_PASSWORD']
            GRAMB_JWT_KEY = $local['GRAMB_JWT_KEY']
        }
        $anteriores = @{}
        try {
            foreach ($chave in $variaveis.Keys) {
                $anteriores[$chave] = [Environment]::GetEnvironmentVariable($chave, 'Process')
                [Environment]::SetEnvironmentVariable($chave, $variaveis[$chave], 'Process')
            }
            $api = Iniciar-Processo 'backend' $dotnet "Gramb.Api.dll --urls $apiUrl" $publicacao
        } finally {
            foreach ($chave in $anteriores.Keys) {
                [Environment]::SetEnvironmentVariable($chave, $anteriores[$chave], 'Process')
            }
        }
    }
    Aguardar 'API' {
        $resposta = Consultar-Http "$apiUrl/api/autenticacao/sessao"
        return ($null -ne $resposta -and $resposta.Codigo -eq 401)
    } $api
    Write-Host 'API disponivel na porta 5080.'

    $vite = $null
    if (@(Buscar-Ouvinte 5173).Count -eq 0) {
        $vite = Iniciar-Processo 'frontend' $node 'node_modules/vite/bin/vite.js preview --configLoader runner --host 127.0.0.1 --port 5173 --strictPort' $web
    }
    Aguardar 'Frontend' {
        $pagina = Consultar-Http $webUrl
        $proxy = Consultar-Http "$webUrl/api/autenticacao/sessao"
        return ($null -ne $pagina -and $pagina.Codigo -eq 200 -and $pagina.Corpo -match '<title>GRAMB' -and
            $null -ne $proxy -and $proxy.Codigo -eq 401)
    } $vite
    Write-Host "GRAMB disponivel em $webUrl"
} finally {
    if ($travado) { $mutex.ReleaseMutex() }
    $mutex.Dispose()
}
