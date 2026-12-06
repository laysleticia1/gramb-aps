using Gramb.Application;
using Gramb.Domain;
using Xunit;

namespace Gramb.Tests;

/// <summary>UC23 (busca por CNS/CPF fictícios e cadastro mínimo) e UC24 (complemento, prioridade e pendência não resolvida).</summary>
public sealed class SolicitacaoTests
{
    private static readonly Sessao Sms = new("sms", Perfil.OperadorSms, ReferenciaDemo.Municipio);

    private static (SolicitacaoService Servico, RepositorioMemoria Repo) Cenario()
    {
        var repo = new RepositorioMemoria();
        var relogio = new RelogioFixo(new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero));
        return (new SolicitacaoService(repo, new EscopoPolicy(), new AuditoriaService(repo, relogio), relogio), repo);
    }

    [Theory] // V13: só documentos que não podem ser reais
    [InlineData("000000000000001", null, true)]
    [InlineData("700000000000001", null, false)]   // prefixo de CNS real
    [InlineData(null, "00000000100", true)]        // dígito verificador propositalmente inválido
    [InlineData(null, "111.111.111-11", true)]     // repetido nunca é CPF válido
    public void DocumentoPrecisaSerFicticio(string? cns, string? cpf, bool aceito)
    {
        var paciente = new Paciente(Guid.NewGuid(), "FIC-1", "Paciente Fictício", ReferenciaDemo.Municipio);
        if (aceito) paciente.DefinirDocumentos(cns, cpf);
        else Assert.Throws<RegraException>(() => paciente.DefinirDocumentos(cns, cpf));
    }

    [Fact] // CPF com dígito verificador válido é recusado; o número é montado no teste, nenhum CPF válido fica no código
    public void CpfComDigitoValidoERecusado()
    {
        var baseCpf = "000000001";
        var valido = Enumerable.Range(0, 100).Select(d => baseCpf + d.ToString("00")).Single(Documentos.CpfValido);
        Assert.Throws<RegraException>(() =>
            new Paciente(Guid.NewGuid(), "FIC-2", "Paciente Fictício", ReferenciaDemo.Municipio).DefinirDocumentos(null, valido));
    }

    [Fact] // UC23 passos 1-2 e A1: não encontrado → cadastro mínimo → encontrado; outro município não é visível (RF16)
    public async Task BuscaECadastroMinimo()
    {
        var (servico, repo) = Cenario();
        Assert.Null(await servico.BuscarPaciente(Sms, "000.000.000.000.077", default));
        var novo = await servico.CadastrarPaciente(Sms, new("Paciente Fictício Novo", "000000000000077", null), default);
        Assert.StartsWith("FIC-", novo.Codigo);
        Assert.Equal(novo.Id, (await servico.BuscarPaciente(Sms, "000000000000077", default))!.Id);
        Assert.Null(await servico.BuscarPaciente(new Sessao("sms2", Perfil.OperadorSms, "Outro Município"), "000000000000077", default));
        await Assert.ThrowsAsync<RegraException>(() => servico.CadastrarPaciente(Sms, new("Repetido", "000000000000077", null), default));
        Assert.Equal(3, repo.Consultar<Auditoria>().Count(a => a.Operacao == "Buscar paciente")); // RNF14
    }

    [Fact] // UC24: complemento e prioridade contam como ajuste; sem mudança, E1
    public void ReenvioComComplementoEPrioridade()
    {
        var agora = DateTimeOffset.UtcNow;
        var solicitacao = new Solicitacao(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), ReferenciaDemo.Municipio, 1, "J", "D");
        solicitacao.Transitar(Estado.AguardandoAvaliacao, "sms", agora);
        solicitacao.Transitar(Estado.Retornada, "medico", agora, "Anexar exame fictício.");
        Assert.Throws<RegraException>(() => solicitacao.Reenviar("J", "D", "sms", agora));
        solicitacao.Reenviar("J", "D", "sms", agora, complemento: "Exame fictício: resultado normal.", prioridade: 2);
        Assert.Equal((Estado.AguardandoAvaliacao, 2, "Exame fictício: resultado normal."),
            (solicitacao.Estado, solicitacao.Prioridade, solicitacao.Complemento));
    }
}
