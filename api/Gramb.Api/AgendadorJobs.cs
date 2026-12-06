using Gramb.Application;
using Gramb.Domain;

namespace Gramb.Api;

/// <summary>Ator Temporizador (AD10): carga, alertas após a carga, falta automática em 48 h e reprocesso do Outbox.</summary>
public sealed class AgendadorJobs(IServiceScopeFactory escopos, ParametroService parametros, TimeProvider relogio,
    ILogger<AgendadorJobs> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10));
        do
        {
            await Executar("carga do CMCE", CargaEIndicadores, stoppingToken);
            await Executar("alertas", (s, ct) => s.GetRequiredService<AlertaService>().Gerar(ct), stoppingToken);
            await Executar("falta automática", (s, ct) => s.GetRequiredService<AtendimentoService>().RegistrarFaltasAutomaticas(ct),
                stoppingToken);
            await Executar("outbox", ReprocessarOutbox, stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task Executar(string nome, Func<IServiceProvider, CancellationToken, Task> acao, CancellationToken ct)
    {
        try
        {
            using var escopo = escopos.CreateScope();
            await acao(escopo.ServiceProvider, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("Falha no job {Job} ({Tipo}).", nome, ex.GetType().Name);
        }
    }

    private async Task CargaEIndicadores(IServiceProvider servicos, CancellationToken ct)
    {
        var repo = servicos.GetRequiredService<IRepositorio>();
        var carga = servicos.GetRequiredService<CargaCmceService>();
        var agora = relogio.GetUtcNow();
        var local = TimeZoneInfo.ConvertTime(agora, parametros.Fuso);
        var competencia = parametros.Competencia(agora);
        var ultimaValida = repo.Consultar<Carga>().Where(x => x.Resultado != ResultadoCarga.Falha)
            .OrderByDescending(x => x.Instante).FirstOrDefault();
        var ultimaTentativa = repo.Consultar<Carga>().OrderByDescending(x => x.Instante).FirstOrDefault();
        var semHistorico = !repo.Consultar<Indicador>().Any(x => x.Competencia < competencia);
        // P-C02: carga diária a partir da hora configurada (madrugada); a primeira execução não espera a janela.
        var devida = ultimaValida is null || semHistorico ||
            (TimeZoneInfo.ConvertTime(ultimaValida.Instante, parametros.Fuso).Date < local.Date && local.Hour >= parametros.Valores.HoraCarga);
        // UC09 E1: depois de uma falha, só tenta de novo após o intervalo configurado.
        var aguardando = ultimaTentativa is not null && (ultimaTentativa.Resultado == ResultadoCarga.Falha || semHistorico) &&
            agora - ultimaTentativa.Instante < TimeSpan.FromMinutes(parametros.Valores.CargaNovaTentativaMinutos);
        if (devida && !aguardando)
            await carga.Carregar(ct);
        else
            await carga.AtualizarIndicadores(ct);
    }

    /// <summary>AD04 e R02: novas tentativas nos intervalos configurados; esgotadas, o evento fica "Falhou".</summary>
    private async Task ReprocessarOutbox(IServiceProvider servicos, CancellationToken ct)
    {
        var repo = servicos.GetRequiredService<IRepositorio>();
        var cmce = servicos.GetRequiredService<ICmceGateway>();
        var agora = relogio.GetUtcNow();
        var intervalos = parametros.Valores.OutboxIntervalosMinutos;
        var pendencias = repo.Consultar<OutboxSync>().Where(x => x.Situacao == SituacaoSync.Pendente)
            .OrderBy(x => x.Proxima).ToArray();
        foreach (var evento in pendencias.Where(x => x.Proxima <= agora))
        {
            if (evento.Operacao == "desmarcar" && pendencias.Any(x => x.AlvoId == evento.AlvoId &&
                x.Operacao == "marcar")) continue;
            try
            {
                await cmce.Enviar(evento, ct);
                evento.Situacao = SituacaoSync.Enviado;
                evento.UltimoErro = null;
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException)
            {
                evento.UltimoErro = ex.Message;
                if (evento.Falhas < intervalos.Length)
                    evento.Proxima = agora.AddMinutes(intervalos[evento.Falhas]);
                else
                    evento.Situacao = SituacaoSync.Falhou;
                evento.Falhas++;
            }
            await repo.Salvar(ct);
        }
    }
}
