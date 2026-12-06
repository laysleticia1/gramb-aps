using Gramb.Application;
using Gramb.Domain;
using Xunit;

namespace Gramb.Tests;

/// <summary>UC19 e UC20: RN07 hierárquica, rascunho (A2), período anterior (A1), município de outra Geres (E2) e auditoria.</summary>
public sealed class CotaTests
{
    private static readonly DateOnly Mes = new(2026, 12, 1);
    private static readonly Guid Item = Guid.NewGuid();
    private static readonly Sessao Gramb = new("gestor", Perfil.GestorGramb, null);
    private static readonly Sessao Geres = new("geres", Perfil.GestorGeres, ReferenciaDemo.Geres);

    private static (CotaService Servico, RepositorioMemoria Repo) Cenario(int vagas = 10)
    {
        var repo = new RepositorioMemoria();
        var agenda = new Agenda(Guid.NewGuid(), Item, Mes, ReferenciaDemo.Unidade, ReferenciaDemo.Geres);
        repo.Adicionar(agenda);
        for (var i = 0; i < vagas; i++) repo.Adicionar(new Vaga(Guid.NewGuid(), agenda.Id, new DateTimeOffset(2026, 12, 10, 8 + i, 0, 0, TimeSpan.Zero)));
        var relogio = new RelogioFixo(new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero));
        var parametros = new ParametroService(new Parametros { LimiteDesatualizacaoHoras = 48, FusoHorario = "America/Recife" });
        var auditoria = new AuditoriaService(repo, relogio);
        var painel = new PainelService(repo, new EscopoPolicy(), auditoria, parametros, relogio);
        return (new CotaService(repo, new EscopoPolicy(), painel, auditoria, new NotificacaoService(repo, relogio)), repo);
    }

    private static RemanejamentoCmd Mover(string origem, string destino, int quantidade, string? justificativa = "Sobra de vagas") =>
        new(Item, Mes, origem, destino, quantidade, justificativa);

    [Fact] // UC22: entre Geres, só o saldo não distribuído (E1); justificativa obrigatória (E3); total preservado; Geres avisadas
    public async Task RemanejamentoEntreGeres()
    {
        var (servico, repo) = Cenario();
        await servico.Liberar(Gramb, Cmd(false, (ReferenciaDemo.Geres, 6), (ReferenciaDemo.GeresII, 2)), default);
        await servico.Distribuir(Geres, Cmd(false, (ReferenciaDemo.Municipio, 4)), default);

        await Assert.ThrowsAsync<RegraException>(() => servico.Remanejar(Gramb, Mover(ReferenciaDemo.Geres, ReferenciaDemo.GeresII, 2, " "), default));
        await Assert.ThrowsAsync<RegraException>(() => servico.Remanejar(Gramb, Mover(ReferenciaDemo.Geres, ReferenciaDemo.GeresII, 3), default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => servico.Remanejar(Geres, Mover(ReferenciaDemo.Geres, ReferenciaDemo.GeresII, 1), default));

        var saldos = await servico.Remanejar(Gramb, Mover(ReferenciaDemo.Geres, ReferenciaDemo.GeresII, 2), default);
        Assert.Equal(4, saldos.Single(x => x.Regional && x.Territorio == ReferenciaDemo.Geres).Quantidade);
        Assert.Equal(4, saldos.Single(x => x.Regional && x.Territorio == ReferenciaDemo.GeresII).Quantidade);
        Assert.Equal(8, repo.Consultar<Cota>().Where(x => x.Municipio == null).Sum(x => x.Quantidade)); // total preservado
        Assert.Equal(2, repo.Consultar<Notificacao>().Count(x => x.Destino == Perfil.GestorGeres));
        Assert.Contains(repo.Consultar<Auditoria>(), a => a.Operacao == "Remanejar cota" && a.Novo!.Contains("Sobra de vagas"));
    }

    [Fact] // UC22: entre municípios de Geres diferentes, as cotas das Geres acompanham (RN07 continua valendo)
    public async Task RemanejamentoEntreMunicipiosDeGeresDiferentes()
    {
        var (servico, repo) = Cenario();
        await servico.Liberar(Gramb, Cmd(false, (ReferenciaDemo.Geres, 6)), default);
        await servico.Distribuir(Geres, Cmd(false, (ReferenciaDemo.Municipio, 5)), default);
        repo.Consultar<Cota>().Single(x => x.Municipio == ReferenciaDemo.Municipio).Debitar();

        await Assert.ThrowsAsync<RegraException>(() => servico.Remanejar(Gramb, Mover(ReferenciaDemo.Municipio, ReferenciaDemo.MunicipioII, 5), default));
        var saldos = await servico.Remanejar(Gramb, Mover(ReferenciaDemo.Municipio, ReferenciaDemo.MunicipioII, 3), default);
        Assert.Equal((2, 1), (saldos.Single(x => x.Territorio == ReferenciaDemo.Municipio).Quantidade,
            saldos.Single(x => x.Territorio == ReferenciaDemo.Municipio).Usadas));
        Assert.Equal(3, saldos.Single(x => x.Territorio == ReferenciaDemo.MunicipioII).Quantidade);
        Assert.Equal(3, saldos.Single(x => x.Regional && x.Territorio == ReferenciaDemo.GeresII).Quantidade);
        Assert.Equal(3, saldos.Single(x => x.Regional && x.Territorio == ReferenciaDemo.Geres).Quantidade);
    }

    [Fact] // UC22 A1: o Gestor Geres sugere e o Gestor GRAMB é avisado
    public async Task SugestaoAvisaGestorGramb()
    {
        var (servico, repo) = Cenario();
        repo.Adicionar(new ItemAgendamento(Item, "Cardiologia"));
        await servico.Liberar(Gramb, Cmd(false, (ReferenciaDemo.Geres, 6), (ReferenciaDemo.GeresII, 2)), default);
        await servico.Distribuir(Geres, Cmd(false, (ReferenciaDemo.Municipio, 4)), default);
        var antes = repo.Consultar<Notificacao>().Count();

        // V19: mesmas regras do remanejamento — nível misto, origem = destino, sem saldo e origem de outra Geres são recusados.
        await Assert.ThrowsAsync<RegraException>(() => servico.Sugerir(Geres, Mover(ReferenciaDemo.Municipio, ReferenciaDemo.Geres, 1), default));
        await Assert.ThrowsAsync<RegraException>(() => servico.Sugerir(Geres, Mover(ReferenciaDemo.Municipio, ReferenciaDemo.Municipio, 1), default));
        await Assert.ThrowsAsync<RegraException>(() => servico.Sugerir(Geres, Mover(ReferenciaDemo.Municipio, ReferenciaDemo.MunicipioB, 5), default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => servico.Sugerir(Geres, Mover(ReferenciaDemo.GeresII, ReferenciaDemo.Geres, 1), default));
        Assert.Equal(antes, repo.Consultar<Notificacao>().Count());

        await servico.Sugerir(Geres, Mover(ReferenciaDemo.Municipio, ReferenciaDemo.MunicipioB, 2), default);
        var aviso = Assert.Single(repo.Consultar<Notificacao>().Where(x => x.Destino == Perfil.GestorGramb));
        Assert.Equal(Perfil.GestorGramb, aviso.Destino);
        Assert.Contains("Cardiologia", aviso.Mensagem);
    }

    private static CotasCmd Cmd(bool rascunho, params (string Territorio, int Quantidade)[] linhas) =>
        new(Item, Mes, linhas.Select(x => new LinhaCotaCmd(x.Territorio, x.Quantidade)).ToArray(), rascunho);

    [Fact] // UC19 + RN07: soma das Geres ≤ oferta; E1 mostra o excesso
    public async Task LiberacaoRespeitaAOferta()
    {
        var (servico, repo) = Cenario(vagas: 10);
        var erro = await Assert.ThrowsAsync<RegraException>(() =>
            servico.Liberar(Gramb, Cmd(false, (ReferenciaDemo.Geres, 7), (ReferenciaDemo.GeresII, 5)), default));
        Assert.Contains("em 2 vaga", erro.Message);
        var dto = await servico.Liberar(Gramb, Cmd(false, (ReferenciaDemo.Geres, 6), (ReferenciaDemo.GeresII, 4)), default);
        Assert.Equal((10, 10, 0), (dto.Oferta, dto.Liberado, dto.Saldo));
        Assert.Contains(repo.Consultar<Auditoria>(), a => a.Operacao == "Liberar cota à Geres");
        Assert.Throws<UnauthorizedAccessException>(() => servico.Liberacao(Geres, Item, Mes));
    }

    [Fact] // UC19 A2: rascunho não altera o saldo oficial
    public async Task RascunhoNaoAlteraSaldoOficial()
    {
        var (servico, _) = Cenario();
        var dto = await servico.Liberar(Gramb, Cmd(true, (ReferenciaDemo.Geres, 8)), default);
        var linha = dto.Linhas.Single(x => x.Territorio == ReferenciaDemo.Geres);
        Assert.Equal((0, 8), (linha.Quantidade, linha.Proposta!.Value));
        Assert.Equal(0, dto.Liberado);
    }

    [Fact] // UC20 + RN07: soma dos municípios ≤ cota da Geres; E2 recusa município de outra Geres
    public async Task DistribuicaoRespeitaACotaDaGeresEOTerritorio()
    {
        var (servico, _) = Cenario();
        await Assert.ThrowsAsync<RegraException>(() =>
            servico.Distribuir(Geres, Cmd(false, (ReferenciaDemo.Municipio, 1)), default)); // ainda sem cota liberada
        await servico.Liberar(Gramb, Cmd(false, (ReferenciaDemo.Geres, 6)), default);

        await Assert.ThrowsAsync<RegraException>(() =>
            servico.Distribuir(Geres, Cmd(false, (ReferenciaDemo.MunicipioII, 1)), default));
        var excesso = await Assert.ThrowsAsync<RegraException>(() =>
            servico.Distribuir(Geres, Cmd(false, (ReferenciaDemo.Municipio, 4), (ReferenciaDemo.MunicipioB, 3)), default));
        Assert.Contains("em 1 vaga", excesso.Message);

        var dto = await servico.Distribuir(Geres, Cmd(false, (ReferenciaDemo.Municipio, 4), (ReferenciaDemo.MunicipioB, 2)), default);
        Assert.Equal((6, 6, 0), (dto.CotaGeres, dto.Distribuido, dto.Saldo));
    }

    [Fact] // RN07: a Geres não pode cair abaixo do que já distribuiu, nem o município abaixo do que já usou
    public async Task CotaNaoCaiAbaixoDoUsoOuDistribuicao()
    {
        var (servico, repo) = Cenario();
        await servico.Liberar(Gramb, Cmd(false, (ReferenciaDemo.Geres, 6)), default);
        await servico.Distribuir(Geres, Cmd(false, (ReferenciaDemo.Municipio, 4)), default);
        await Assert.ThrowsAsync<RegraException>(() => servico.Liberar(Gramb, Cmd(false, (ReferenciaDemo.Geres, 3)), default));

        repo.Consultar<Cota>().Single(x => x.Municipio == ReferenciaDemo.Municipio).Debitar();
        repo.Consultar<Cota>().Single(x => x.Municipio == ReferenciaDemo.Municipio).Debitar();
        await Assert.ThrowsAsync<RegraException>(() => servico.Distribuir(Geres, Cmd(false, (ReferenciaDemo.Municipio, 1)), default));
    }

    [Fact] // UC19 A1: a tela traz a distribuição do período anterior como base
    public async Task PeriodoAnteriorDisponivelComoBase()
    {
        var (servico, repo) = Cenario();
        repo.Adicionar(new Cota(Guid.NewGuid(), Item, ReferenciaDemo.GeresII, null, Mes.AddMonths(-1), 3));
        var dto = servico.Liberacao(Gramb, Item, Mes);
        Assert.Equal(3, dto.Linhas.Single(x => x.Territorio == ReferenciaDemo.GeresII).Anterior);
        await Task.CompletedTask;
    }
}
