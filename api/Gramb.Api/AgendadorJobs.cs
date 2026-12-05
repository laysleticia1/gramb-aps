using Gramb.Application;
using Gramb.Domain;

namespace Gramb.Api;

public sealed class AgendadorJobs(IServiceScopeFactory escopos, IConfiguration configuracao, TimeProvider relogio,
    ILogger<AgendadorJobs> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10));
        do
        {
            try
            {
                using var escopo = escopos.CreateScope();
                var repo = escopo.ServiceProvider.GetRequiredService<IRepositorio>();
                var carga = escopo.ServiceProvider.GetRequiredService<CargaCmceService>();
                var agora = relogio.GetUtcNow();
                var hoje = agora.ToOffset(TimeSpan.FromHours(-3)).Date;
                var ultima = repo.Consultar<Carga>().OrderByDescending(x => x.Instante).FirstOrDefault();
                if (ultima is null || ultima.Instante.ToOffset(TimeSpan.FromHours(-3)).Date < hoje)
                    await carga.Carregar(stoppingToken);
                else
                    await carga.AtualizarIndicadores(stoppingToken);

                var cmce = escopo.ServiceProvider.GetRequiredService<ICmceGateway>();
                var intervalos = configuracao.GetSection("Cmce:IntervalosMinutos").Get<int[]>() ?? [1, 5, 15];
                var pendencias = repo.Consultar<OutboxSync>().Where(x => !x.Enviado).OrderBy(x => x.Proxima).ToArray();
                foreach (var evento in pendencias.Where(x => x.Proxima <= agora && x.Falhas <= intervalos.Length))
                {
                    if (evento.Operacao == "desmarcar" && pendencias.Any(x => x.AgendamentoId == evento.AgendamentoId &&
                        x.Operacao == "marcar" && !x.Enviado)) continue;
                    try
                    {
                        await cmce.Enviar(evento, stoppingToken);
                        evento.Enviado = true;
                    }
                    catch (HttpRequestException)
                    {
                        if (evento.Falhas < intervalos.Length)
                            evento.Proxima = agora.AddMinutes(intervalos[evento.Falhas]);
                        evento.Falhas++;
                    }
                    await repo.Salvar(stoppingToken);
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Falha no processamento em segundo plano ({Tipo}).", ex.GetType().Name);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
