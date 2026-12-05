using Gramb.Application;
using Gramb.Domain;
using Xunit;

namespace Gramb.Tests;

public sealed class RegrasTests
{
    [Fact]
    public void CotaBloqueiaSaldoNegativoERestituiUmaVaga()
    {
        var cota = new Cota(Guid.NewGuid(), Guid.NewGuid(), "Geres", "Município", new(2026, 12, 1), 1);
        cota.Debitar();
        Assert.Throws<RegraException>(cota.Debitar);
        Assert.Equal(0, cota.Saldo);
        cota.Restituir();
        Assert.Equal(1, cota.Saldo);
        Assert.Equal(2, cota.Version);
        Assert.Throws<RegraException>(cota.Restituir);
    }

    [Fact]
    public void VagaBloqueiaSegundaOcupacao()
    {
        var vaga = new Vaga(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow);
        vaga.Ocupar();
        Assert.Throws<RegraException>(vaga.Ocupar);
        vaga.Liberar();
        Assert.False(vaga.Ocupada);
        Assert.Equal(2, vaga.Version);
    }

    [Fact]
    public void SolicitacaoRetornadaExigeMotivoEPermiteReenvio()
    {
        var solicitacao = new Solicitacao(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Município", 2, "Exemplo", "Fictício");
        var agora = DateTimeOffset.UtcNow;
        Assert.Throws<RegraException>(() => solicitacao.Transitar(Estado.Marcada, "sms", agora));
        solicitacao.Transitar(Estado.AguardandoAvaliacao, "sms", agora);
        Assert.Throws<RegraException>(() => solicitacao.Transitar(Estado.Retornada, "medico", agora));
        var evento = solicitacao.Transitar(Estado.Retornada, "medico", agora, "Complementar dados.");
        Assert.Equal("medico", evento.Autor);
        Assert.Equal("Complementar dados.", evento.Motivo);
        solicitacao.Transitar(Estado.AguardandoAvaliacao, "sms", agora);
        Assert.Equal(Estado.AguardandoAvaliacao, solicitacao.Estado);
    }

    [Fact]
    public void DivisaoPorZeroIndicaValorNaoAplicavel() =>
        Assert.Null(PainelService.Dividir(4, 0));

    [Fact]
    public void OperadorMunicipalNaoPodeAcessarOutroMunicipio() =>
        Assert.Throws<UnauthorizedAccessException>(() => new EscopoPolicy().Municipio(
            new Sessao("sms", Perfil.OperadorSms, "Origem"), "Outro"));
}
