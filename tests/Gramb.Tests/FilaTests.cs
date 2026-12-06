using Gramb.Application;
using Gramb.Domain;
using Xunit;

namespace Gramb.Tests;

/// <summary>UC29: ordem da RN08, posição, filtros, paginação, escopo (RF16) e visão agregada do gestor (A1, D10).</summary>
public sealed class FilaTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Item = Guid.NewGuid();

    private static FilaService Cenario()
    {
        var repo = new RepositorioMemoria();
        repo.Adicionar(new ItemAgendamento(Item, "Cardiologia"));
        repo.Adicionar(new Cota(Guid.NewGuid(), Item, "Geres A", "Município A", new(2026, 12, 1), 10));
        (string Municipio, int Prioridade, int Dias)[] entradas =
            [("Município A", 1, 30), ("Município A", 3, 10), ("Município A", 3, 20), ("Município B", 2, 5)];
        var ordem = 0;
        foreach (var (municipio, prioridade, dias) in entradas)
            repo.Adicionar(new EntradaFila(Guid.NewGuid(), Guid.NewGuid(), Item, municipio, prioridade, Agora.AddDays(-dias), ++ordem));
        return new FilaService(repo, new EscopoPolicy(), new RelogioFixo(Agora));
    }

    [Fact]
    public void OrdemPosicaoEPaginacao()
    {
        var fila = Cenario().Listar(new Sessao("central", Perfil.OperadorCentral, null), new FiltroFila(Municipio: "Município A", Tamanho: 2));
        Assert.Equal(3, fila.Total);
        Assert.Equal([1, 2], fila.Entradas.Select(x => x.Posicao));
        Assert.Equal([3, 3], fila.Entradas.Select(x => x.Prioridade)); // RN08: prioridade 3 antes
        Assert.Equal(20, fila.Entradas[0].EsperaDias);                // empate: autorizada há mais tempo primeiro

        var segunda = Cenario().Listar(new Sessao("central", Perfil.OperadorCentral, null),
            new FiltroFila(Municipio: "Município A", Pagina: 2, Tamanho: 2));
        Assert.Equal(3, Assert.Single(segunda.Entradas).Posicao);
    }

    [Fact]
    public void FiltroDePrioridadeMantemPosicaoReal()
    {
        var fila = Cenario().Listar(new Sessao("central", Perfil.OperadorCentral, null), new FiltroFila(Prioridade: 1));
        Assert.Equal(3, Assert.Single(fila.Entradas).Posicao);
    }

    [Fact]
    public void SmsVeSoOProprioMunicipioETamanhoELimitado()
    {
        var servico = Cenario();
        var sms = new Sessao("sms", Perfil.OperadorSms, "Município B");
        Assert.All(servico.Listar(sms, new FiltroFila()).Entradas, x => Assert.Equal("Município B", x.Municipio));
        Assert.Throws<RegraException>(() => servico.Listar(sms, new FiltroFila(Tamanho: 1000)));
    }

    [Fact]
    public void GestorVeSoResumoAgregadoDaSuaGeres()
    {
        var servico = Cenario();
        var geres = new Sessao("geres", Perfil.GestorGeres, "Geres A");
        Assert.Throws<UnauthorizedAccessException>(() => servico.Listar(geres, new FiltroFila()));
        var resumo = Assert.Single(servico.Resumo(geres, null));
        Assert.Equal("Município A", resumo.Municipio);
        Assert.Equal(3, resumo.Total);
        Assert.Equal(20m, resumo.TempoMedioDias);
        Assert.Equal(2, resumo.Prioridade3);
        Assert.Equal(2, servico.Resumo(new Sessao("gestor", Perfil.GestorGramb, null), null).Length);
    }
}
