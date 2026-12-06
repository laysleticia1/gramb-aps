using Gramb.Application;
using Gramb.Domain;
using Xunit;

namespace Gramb.Tests;

/// <summary>Repositório em memória para testar Services sem banco (os Services usam LINQ síncrono).</summary>
internal sealed class RepositorioMemoria : IRepositorio
{
    private readonly List<object> itens = [];
    public IQueryable<T> Consultar<T>() where T : class => itens.OfType<T>().AsQueryable();
    public void Adicionar<T>(T entidade) where T : class => itens.Add(entidade);
    public void Remover<T>(T entidade) where T : class => itens.Remove(entidade);
    public Task Salvar(CancellationToken ct = default) => Task.CompletedTask;
    public Task Transacao(Func<Task> acao, CancellationToken ct = default) => acao();
}

internal sealed class RelogioFixo(DateTimeOffset agora) : TimeProvider
{
    public DateTimeOffset Agora { get; set; } = agora;
    public override DateTimeOffset GetUtcNow() => Agora;
}

public sealed class PainelEFaltasTests
{
    private static readonly Parametros Valores = new()
    {
        FaixaVerdeAte = 1.5m, FaixaAmarelaAte = 3m, FaixaLaranjaAte = 5m,
        OcupacaoMinimaPadrao = 0.70m, CoberturaMaximaPadrao = 1.30m,
        OcupacaoMinimaPermitidaDe = 0.01m, OcupacaoMinimaPermitidaAte = 1m,
        CoberturaMaximaPermitidaDe = 0.5m, CoberturaMaximaPermitidaAte = 5m,
        LimiteDesatualizacaoHoras = 48, PrazoFaltaAutomaticaHoras = 48, PrazoCorrecaoFaltaDias = 7,
        OutboxIntervalosMinutos = [1, 5, 15], MesesHistorico = 6, FusoHorario = "America/Recife"
    };
    private static readonly ParametroService Parametros = new(Valores);

    private static Indicador Novo(int oferta, int ocupacao, int demanda, int fila, int faltas = 0)
    {
        var x = new Indicador(Guid.NewGuid(), Guid.NewGuid(), "Unidade", "Geres", new(2026, 12, 1));
        x.Atualizar(fila, oferta, ocupacao, demanda, fila, faltas, ocupacao - faltas, 0, 0);
        return x;
    }

    [Fact] // RN01
    public void FormulasDaRn01()
    {
        var x = Novo(oferta: 100, ocupacao: 80, demanda: 50, fila: 200, faltas: 8);
        Assert.Equal(0.8m, x.TaxaOcupacao);
        Assert.Equal(0.2m, x.PerdaPrimaria);
        Assert.Equal(0.1m, x.PerdaSecundaria);
        Assert.Equal(2m, x.Cobertura);
        Assert.Equal(4m, x.PressaoFila);
        Assert.Equal(20, x.VagasLivres);
        Assert.Equal(10m, x.MesesParaZerar);
        Assert.Equal(-50, x.CrescimentoMensal);
        Assert.Equal(4m, x.PrazoRealista); // 200 ÷ (100 − 50)
    }

    [Fact] // RN01: divisão por zero é "não aplicável"; UC13 A1: oferta insuficiente não tem prazo
    public void DivisaoPorZeroEOfertaInsuficiente()
    {
        var x = Novo(oferta: 0, ocupacao: 0, demanda: 0, fila: 10);
        Assert.Null(x.TaxaOcupacao);
        Assert.Null(x.Cobertura);
        Assert.Null(x.PressaoFila);
        Assert.True(x.OfertaInsuficiente);
        Assert.Null(x.PrazoRealista);
    }

    [Theory] // RN02: faixas até 1,5 / 3 / 5 / acima de 5
    [InlineData(1.5, Faixa.Verde)]
    [InlineData(1.51, Faixa.Amarelo)]
    [InlineData(3, Faixa.Amarelo)]
    [InlineData(5, Faixa.Laranja)]
    [InlineData(5.01, Faixa.Vermelho)]
    public void FaixasDoScore(decimal score, Faixa esperada) => Assert.Equal(esperada, Parametros.Faixas.Classificar(score));

    [Theory] // RN03: tabela de decisão com 70% e 1,30
    [InlineData(0.70, 1.30, Diagnostico.Equilibrio)]
    [InlineData(0.69, 1.30, Diagnostico.SobreofertaGerenciada)]
    [InlineData(0.69, 1.29, Diagnostico.ParadoxoOperacional)]
    [InlineData(0.70, 1.29, Diagnostico.VazioAssistencial)]
    public void TabelaDoDiagnostico(decimal ocupacao, decimal cobertura, Diagnostico esperado) =>
        Assert.Equal(esperado, Parametros.LimiaresPadrao.Diagnosticar(ocupacao, cobertura));

    [Fact] // UC04 A1/E1 e RN04
    public void ClassificacaoNaoInventaValorECriticoSegueRn04()
    {
        var semDemanda = Novo(oferta: 10, ocupacao: 5, demanda: 0, fila: 3);
        semDemanda.Classificar(Parametros.Faixas, Parametros.LimiaresPadrao);
        Assert.Null(semDemanda.Score);
        Assert.Null(semDemanda.Faixa);
        Assert.Null(semDemanda.Diagnostico);
        Assert.False(semDemanda.Critico);

        var vazio = Novo(oferta: 60, ocupacao: 55, demanda: 80, fila: 100); // pressão 1,25 verde, mas Vazio Assistencial
        vazio.Classificar(Parametros.Faixas, Parametros.LimiaresPadrao);
        Assert.Equal(Faixa.Verde, vazio.Faixa);
        Assert.Equal(Diagnostico.VazioAssistencial, vazio.Diagnostico);
        Assert.True(vazio.Critico);

        var vermelho = Novo(oferta: 100, ocupacao: 40, demanda: 10, fila: 60);
        vermelho.Classificar(Parametros.Faixas, Parametros.LimiaresPadrao);
        Assert.Equal(Faixa.Vermelho, vermelho.Faixa);
        Assert.True(vermelho.Critico);
    }

    [Fact] // UC06 E1
    public void LimiarForaDaFaixaNaoEGravado()
    {
        var limiar = new Limiar(Guid.NewGuid(), Limiar.CoberturaMaxima, 1.30m);
        Assert.Throws<RegraException>(() => limiar.Atualizar(9m, 0.5m, 5m, "gestor", DateTimeOffset.UtcNow));
        Assert.Equal(1.30m, limiar.Valor);
        limiar.Atualizar(1.5m, 0.5m, 5m, "gestor", DateTimeOffset.UtcNow);
        Assert.Equal("gestor", limiar.AtualizadoPor);
    }

    [Fact] // UC07 A1: alerta lido continua identificável, sem trocar quem leu
    public void AlertaLidoUmaVez()
    {
        var alerta = new Alerta(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "U", "G", new(2026, 12, 1), 6m, Faixa.Vermelho,
            null, DateTimeOffset.UtcNow);
        var primeira = DateTimeOffset.UtcNow;
        alerta.Ler("gestor", primeira);
        alerta.Ler("outro", primeira.AddHours(1));
        Assert.Equal("gestor", alerta.LidoPor);
        Assert.Equal(primeira, alerta.LidoEm);
    }

    [Fact] // UC02 E2 e RF16
    public void FiltroForaDoEscopoEBloqueado()
    {
        var escopo = new EscopoPolicy();
        var geres = new Sessao("geres", Perfil.GestorGeres, "Geres A");
        Assert.True(escopo.FiltroPermitido(geres, "Geres A", null));
        Assert.False(escopo.FiltroPermitido(geres, "Geres B", null));
        Assert.True(escopo.FiltroPermitido(new Sessao("gestor", Perfil.GestorGramb, null), "Geres B", null));
    }

    private static (RepositorioMemoria Repo, RelogioFixo Relogio, AtendimentoService Servico, Agendamento Marcacao, Solicitacao Solicitacao)
        Cenario(DateTimeOffset horario)
    {
        var repo = new RepositorioMemoria();
        var relogio = new RelogioFixo(horario);
        var agenda = new Agenda(Guid.NewGuid(), Guid.NewGuid(), new(horario.Year, horario.Month, 1), "Unidade", "Geres");
        var vaga = new Vaga(Guid.NewGuid(), agenda.Id, horario);
        vaga.Ocupar();
        var solicitacao = new Solicitacao(Guid.NewGuid(), Guid.NewGuid(), agenda.ItemId, "Município", 2, "J", "D");
        solicitacao.Transitar(Estado.AguardandoAvaliacao, "sms", horario);
        solicitacao.Transitar(Estado.Autorizada, "medico", horario);
        solicitacao.Transitar(Estado.Marcada, "sms", horario);
        var marcacao = new Agendamento(Guid.NewGuid(), solicitacao.Id, vaga.Id, Guid.NewGuid());
        foreach (var x in new object[] { agenda, vaga, solicitacao, marcacao }) repo.Adicionar(x);
        var servico = new AtendimentoService(repo, new EscopoPolicy(), new AuditoriaService(repo, relogio), Parametros, relogio);
        return (repo, relogio, servico, marcacao, solicitacao);
    }

    [Fact] // UC36 A2, RN11, P-C11: só depois de 48 h sem registro
    public async Task FaltaAutomaticaApos48Horas()
    {
        var horario = new DateTimeOffset(2026, 12, 1, 13, 0, 0, TimeSpan.Zero);
        var (repo, relogio, servico, marcacao, solicitacao) = Cenario(horario);

        relogio.Agora = horario.AddHours(47);
        Assert.Equal(0, await servico.RegistrarFaltasAutomaticas(default));
        Assert.Equal(SituacaoMarcacao.Ativa, marcacao.Situacao);

        relogio.Agora = horario.AddHours(48);
        Assert.Equal(1, await servico.RegistrarFaltasAutomaticas(default));
        Assert.Equal(SituacaoMarcacao.Faltou, marcacao.Situacao);
        Assert.Equal(Estado.Faltou, solicitacao.Estado);
        var registro = Assert.Single(repo.Consultar<Atendimento>());
        Assert.True(registro.Automatico);
        Assert.Contains(repo.Consultar<HistoricoEstado>(), h => h.Autor == AtendimentoService.Temporizador);
        Assert.Equal(0, await servico.RegistrarFaltasAutomaticas(default)); // sem duplicar
    }

    [Fact] // UC36 A2: a unidade corrige a falta automática dentro do prazo; E1 impede novo registro
    public async Task CorrecaoDaFaltaAutomatica()
    {
        var horario = new DateTimeOffset(2026, 12, 1, 13, 0, 0, TimeSpan.Zero);
        var (_, relogio, servico, marcacao, solicitacao) = Cenario(horario);
        var sessao = new Sessao("unidade", Perfil.OperadorUe, "Unidade");
        relogio.Agora = horario.AddHours(49);
        await servico.RegistrarFaltasAutomaticas(default);

        await Assert.ThrowsAsync<RegraException>(() => servico.Registrar(sessao, marcacao.Id, true, default));
        await Assert.ThrowsAsync<RegraException>(() => servico.CorrigirFalta(sessao, marcacao.Id, " ", default));
        await servico.CorrigirFalta(sessao, marcacao.Id, "Paciente compareceu; registro esquecido.", default);
        Assert.Equal(SituacaoMarcacao.Realizada, marcacao.Situacao);
        Assert.Equal(Estado.Realizada, solicitacao.Estado);
    }

    [Fact] // P-C11: fora do prazo de correção a falta permanece
    public async Task CorrecaoForaDoPrazoEImpedida()
    {
        var horario = new DateTimeOffset(2026, 12, 1, 13, 0, 0, TimeSpan.Zero);
        var (_, relogio, servico, marcacao, _) = Cenario(horario);
        relogio.Agora = horario.AddHours(49);
        await servico.RegistrarFaltasAutomaticas(default);
        relogio.Agora = relogio.Agora.AddDays(8);
        await Assert.ThrowsAsync<RegraException>(() => servico.CorrigirFalta(
            new Sessao("unidade", Perfil.OperadorUe, "Unidade"), marcacao.Id, "Motivo", default));
        Assert.Equal(SituacaoMarcacao.Faltou, marcacao.Situacao);
    }

    [Fact] // UC35 A1: lote é tudo ou nada; E1 duplicidade no lote
    public async Task LoteRejeitaDuplicidade()
    {
        var horario = new DateTimeOffset(2026, 12, 1, 13, 0, 0, TimeSpan.Zero);
        var (_, relogio, servico, marcacao, _) = Cenario(horario);
        relogio.Agora = horario.AddHours(2);
        var sessao = new Sessao("unidade", Perfil.OperadorUe, "Unidade");
        await Assert.ThrowsAsync<RegraException>(() => servico.RegistrarLote(sessao,
            [new(marcacao.Id, true, null), new(marcacao.Id, false, null)], default));
        Assert.Equal(1, await servico.RegistrarLote(sessao, [new(marcacao.Id, false, "Ausente")], default));
        Assert.Equal(SituacaoMarcacao.Faltou, marcacao.Situacao);
    }
}
