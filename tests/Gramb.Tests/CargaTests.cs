using Gramb.Application;
using Gramb.Domain;
using Xunit;

namespace Gramb.Tests;

internal sealed class CmceFalso : ICmceGateway
{
    public static readonly ItemAgendamento Item = new(Guid.NewGuid(), "Cardiologia");
    public bool Indisponivel { get; set; }
    public string? Versao { get; set; } = LoteCmce.VersaoSuportada;
    public List<MovimentoCmce> Movimentos { get; } = [];

    public IReadOnlyList<ItemAgendamento> LerItens() =>
        Indisponivel ? throw new HttpRequestException("fora do ar") : [Item];
    public LoteCmce LerMovimentos(DateOnly competenciaAtual, int meses) =>
        Indisponivel ? throw new HttpRequestException("fora do ar") : new(Versao, Movimentos);
    public Task Enviar(OutboxSync evento, CancellationToken ct) => Task.CompletedTask;
}

/// <summary>UC09: resultado e volume da carga (RF23), falha do CMCE (E1), estrutura inválida (E2) e registros isolados (P-C09).</summary>
public sealed class CargaTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 6, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Mes = new(2026, 12, 1);
    private static readonly Parametros Valores = new()
    {
        FaixaVerdeAte = 1.5m, FaixaAmarelaAte = 3m, FaixaLaranjaAte = 5m, OcupacaoMinimaPadrao = 0.7m, CoberturaMaximaPadrao = 1.3m,
        LimiteDesatualizacaoHoras = 48, MesesHistorico = 2, FusoHorario = "America/Recife"
    };

    private static MovimentoCmce Movimento(DateOnly competencia, int oferta = 10, int ocupacao = 8, Guid? item = null) =>
        new(item ?? CmceFalso.Item.Id, ReferenciaDemo.UnidadeII, ReferenciaDemo.GeresII, competencia, 30, oferta, ocupacao, 12, 20, 1, 6, 5, 8);

    private static (CargaCmceService Servico, RepositorioMemoria Repo, CmceFalso Cmce) Cenario()
    {
        var repo = new RepositorioMemoria();
        var cmce = new CmceFalso();
        return (new CargaCmceService(repo, cmce, new ParametroService(Valores), new RelogioFixo(Agora)), repo, cmce);
    }

    [Fact]
    public async Task CargaValidaRegistraResultadoVolumeEIndicadores()
    {
        var (servico, repo, cmce) = Cenario();
        cmce.Movimentos.AddRange([Movimento(Mes.AddMonths(-1)), Movimento(Mes)]);
        var carga = await servico.Carregar(default);
        Assert.Equal(ResultadoCarga.Sucesso, carga.Resultado);
        Assert.Equal(2, carga.Volume);
        Assert.NotNull(carga.Fim);
        Assert.Contains(repo.Consultar<Indicador>(), x => x.Unidade == ReferenciaDemo.UnidadeII && x.Competencia == Mes.AddMonths(-1));
        Assert.NotEmpty(repo.Consultar<Agenda>()); // agenda do mês da unidade de demonstração
    }

    [Fact] // UC09 E1: CMCE indisponível registra a falha e não publica nada
    public async Task CmceIndisponivelRegistraFalhaSemPublicar()
    {
        var (servico, repo, cmce) = Cenario();
        cmce.Indisponivel = true;
        var carga = await servico.Carregar(default);
        Assert.Equal(ResultadoCarga.Falha, carga.Resultado);
        Assert.Contains("indisponível", carga.Causa);
        Assert.Empty(repo.Consultar<Indicador>());
        Assert.Single(repo.Consultar<Carga>());
    }

    [Fact] // P-C09: falha de estrutura rejeita a carga inteira
    public async Task EstruturaInvalidaRejeitaTudo()
    {
        var (servico, repo, cmce) = Cenario();
        cmce.Versao = "9.9";
        cmce.Movimentos.Add(Movimento(Mes));
        var carga = await servico.Carregar(default);
        Assert.Equal(ResultadoCarga.Falha, carga.Resultado);
        Assert.Empty(repo.Consultar<Indicador>());
    }

    [Fact] // UC09 A2 e P-C09: registros inválidos isolados e listados; o restante entra
    public async Task RegistrosInvalidosSaoIsoladosEListados()
    {
        var (servico, repo, cmce) = Cenario();
        cmce.Movimentos.AddRange([Movimento(Mes.AddMonths(-1)), Movimento(Mes, oferta: 5, ocupacao: 9),
            Movimento(Mes, item: Guid.NewGuid()), Movimento(Mes.AddMonths(1))]);
        var carga = await servico.Carregar(default, "admin", manual: true);
        Assert.Equal(ResultadoCarga.Parcial, carga.Resultado);
        Assert.Equal((1, 3), (carga.Volume, carga.Rejeitados));
        Assert.True(carga.Manual);
        Assert.Equal(["Competencia", "ItemId", "Ocupacao"],
            repo.Consultar<Inconsistencia>().Where(x => x.CargaId == carga.Id).Select(x => x.Campo).Order());
    }

    [Fact] // Arquitetura R02: só evento com falha volta para a fila de envio
    public void OutboxReprocessaApenasFalhos()
    {
        var evento = new OutboxSync(Guid.NewGuid(), Guid.NewGuid(), "marcar", Agora) { Falhas = 4, Situacao = SituacaoSync.Falhou, UltimoErro = "x" };
        evento.Reprocessar(Agora.AddHours(1));
        Assert.Equal((SituacaoSync.Pendente, 0, null), (evento.Situacao, evento.Falhas, evento.UltimoErro));
        Assert.Throws<RegraException>(() => evento.Reprocessar(Agora));
    }
}
