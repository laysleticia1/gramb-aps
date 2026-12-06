using Gramb.Application;
using Gramb.Domain;
using Xunit;

namespace Gramb.Tests;

/// <summary>UC15–UC18, UC33 A1 e UC34: ciclo da agenda até a realocação dos pacientes afetados (RN07, RN10, RN12).</summary>
public sealed class AgendaTests
{
    private static readonly DateOnly Janeiro = new(2027, 1, 1);
    private static readonly Sessao Ue = new("unidade", Perfil.OperadorUe, ReferenciaDemo.Unidade);
    private static readonly Sessao Central = new("central", Perfil.OperadorCentral, null);
    private static readonly Sessao Sms = new("sms", Perfil.OperadorSms, ReferenciaDemo.Municipio);

    private sealed record Contexto(RepositorioMemoria Repo, AgendaService Agendas, MarcacaoService Marcacoes, ItemAgendamento Item);

    private static Contexto Cenario()
    {
        var repo = new RepositorioMemoria();
        var relogio = new RelogioFixo(new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero));
        var parametros = new ParametroService(new Parametros { FusoHorario = "America/Recife" });
        var escopo = new EscopoPolicy();
        var auditoria = new AuditoriaService(repo, relogio);
        var notificacoes = new NotificacaoService(repo, relogio);
        var item = new ItemAgendamento(Guid.NewGuid(), "Cardiologia");
        repo.Adicionar(item);
        var agendas = new AgendaService(repo, escopo, auditoria, notificacoes, parametros, relogio);
        var marcacoes = new MarcacaoService(repo, escopo, new FilaService(repo, escopo, relogio),
            new ComprovanteService(repo, escopo, auditoria, parametros), auditoria, notificacoes, parametros, relogio);
        return new(repo, agendas, marcacoes, item);
    }

    private static async Task<AgendaDto> AgendaAceita(Contexto c, params string[] horarios)
    {
        var enviada = await c.Agendas.Elaborar(Ue, new(c.Item.Id, Janeiro, horarios, Enviar: true), default);
        return await c.Agendas.Aceitar(Central, enviada.Id, new(enviada.Version, null), default);
    }

    /// <summary>Paciente autorizado na fila e marcado na primeira vaga (UC26 + UC31), com cota municipal.</summary>
    private static async Task<Guid> Marcar(Contexto c, AgendaDto agenda, int cota = 5)
    {
        var paciente = new Paciente(Guid.NewGuid(), "DEMO-T", "Paciente Fictício", ReferenciaDemo.Municipio);
        var solicitacao = new Solicitacao(Guid.NewGuid(), paciente.Id, c.Item.Id, ReferenciaDemo.Municipio, 2, "J", "D");
        var agora = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
        solicitacao.Transitar(Estado.AguardandoAvaliacao, "sms", agora);
        solicitacao.Transitar(Estado.Autorizada, "medico", agora);
        foreach (var x in new object[] { paciente, solicitacao,
                     new EntradaFila(Guid.NewGuid(), solicitacao.Id, c.Item.Id, ReferenciaDemo.Municipio, 2, agora, 1),
                     new Cota(Guid.NewGuid(), c.Item.Id, ReferenciaDemo.Geres, ReferenciaDemo.Municipio, Janeiro, cota) })
            c.Repo.Adicionar(x);
        return (await c.Marcacoes.Marcar(Sms, new(solicitacao.Id, agenda.Vagas[0].VagaId, null), default)).Id;
    }

    [Fact] // UC15: rascunho (A2), E1 (duplicada ou fora da competência), envio com aviso à Central
    public async Task ElaboracaoValidaEEnvia()
    {
        var c = Cenario();
        var erro = await Assert.ThrowsAsync<RegraException>(() =>
            c.Agendas.Elaborar(Ue, new(c.Item.Id, Janeiro, ["2027-01-10T09:00", "2027-01-10T09:00"], false), default));
        Assert.StartsWith("Linha 2", erro.Message);
        await Assert.ThrowsAsync<RegraException>(() =>
            c.Agendas.Elaborar(Ue, new(c.Item.Id, Janeiro, ["2027-02-01T09:00"], false), default));

        var rascunho = await c.Agendas.Elaborar(Ue, new(c.Item.Id, Janeiro, ["2027-01-10T09:00"], false), default);
        Assert.Equal(StatusAgenda.Rascunho, rascunho.Status);
        Assert.Empty(c.Repo.Consultar<Notificacao>());
        var enviada = await c.Agendas.Elaborar(Ue, new(c.Item.Id, Janeiro, ["2027-01-10T09:00", "2027-01-11T09:00"], true), default);
        Assert.Equal((StatusAgenda.Enviada, 2), (enviada.Status, enviada.Vagas.Length));
        Assert.All(enviada.Vagas, v => Assert.Equal(SituacaoVaga.Proposta, v.Situacao));
        Assert.Single(c.Repo.Consultar<Notificacao>(), n => n.Destino == Perfil.OperadorCentral);
        Assert.Empty(c.Agendas.Listar(apenasLivres: false)); // propostas não são oferta antes do UC17
    }

    [Fact] // UC17: aceitar disponibiliza as vagas e registra no CMCE (Outbox); A1 devolve com motivo; E2 versão
    public async Task ConferenciaPelaCentral()
    {
        var c = Cenario();
        var enviada = await c.Agendas.Elaborar(Ue, new(c.Item.Id, Janeiro, ["2027-01-10T09:00"], true), default);
        await Assert.ThrowsAsync<RegraException>(() => c.Agendas.Aceitar(Central, enviada.Id, new(enviada.Version - 1, null), default));
        await Assert.ThrowsAsync<RegraException>(() => c.Agendas.Devolver(Central, enviada.Id, new(enviada.Version, " "), default));
        var aceita = await c.Agendas.Aceitar(Central, enviada.Id, new(enviada.Version, null), default);
        Assert.Equal(StatusAgenda.Aceita, aceita.Status);
        Assert.All(aceita.Vagas, v => Assert.Equal(SituacaoVaga.Disponivel, v.Situacao));
        Assert.Contains(c.Repo.Consultar<OutboxSync>(), x => x.AlvoId == aceita.Id && x.Operacao == "registrarAgenda");
        Assert.Single(c.Agendas.Listar(apenasLivres: true));
    }

    [Fact] // UC16 A3 → UC18 → UC34: alteração com paciente exige confirmação, aprovação e realocação sem duas marcações ativas
    public async Task AlteracaoAprovadaLevaARealocacao()
    {
        var c = Cenario();
        var agenda = await AgendaAceita(c, "2027-01-10T09:00", "2027-01-12T09:00");
        var marcacao = await Marcar(c, agenda);
        var vagaMarcada = agenda.Vagas[0].VagaId;

        var previa = await c.Agendas.Alterar(Ue, agenda.Id, new(null, null, [vagaMarcada], "Médico em férias", false), default);
        Assert.False(previa.Aplicada); // A3: lista os afetados e não muda nada sem confirmação
        Assert.Single(previa.Afetados);
        await Assert.ThrowsAsync<RegraException>(() =>
            c.Agendas.Alterar(Ue, agenda.Id, new(null, null, [vagaMarcada], " ", true), default)); // E1
        var impacto = await c.Agendas.Alterar(Ue, agenda.Id, new(["2027-01-13T10:00"], null, [vagaMarcada], "Médico em férias", true), default);
        Assert.True(impacto.PendenteDeConferencia);
        Assert.Equal(SituacaoVaga.Disponivel, c.Repo.Consultar<Vaga>().Single(x => x.Id == vagaMarcada).Situacao); // ainda não vale (V04)

        var pendentes = Assert.Single(await c.Agendas.AlteracoesPendentes(Central, default));
        await Assert.ThrowsAsync<RegraException>(() => // E2: conferência com versão antiga
            c.Agendas.AprovarAlteracoes(Central, agenda.Id, new(agenda.Version, null), default));
        var afetados = await c.Agendas.AprovarAlteracoes(Central, agenda.Id, new(pendentes.Agenda.Version, null), default);
        Assert.Single(afetados);
        Assert.Equal(SituacaoVaga.Cancelada, c.Repo.Consultar<Vaga>().Single(x => x.Id == vagaMarcada).Situacao);
        Assert.True(c.Repo.Consultar<Agendamento>().Single(x => x.Id == marcacao).AguardandoRealocacao);
        Assert.Contains(c.Repo.Consultar<Notificacao>(), n => n.Destino == Perfil.OperadorSms); // RN12

        var pendente = Assert.Single(await c.Marcacoes.Afetados(Central, default));
        Assert.Equal(2, pendente.Sugestoes.Length); // vaga do dia 12 e a nova do dia 13
        var cota = c.Repo.Consultar<Cota>().Single(x => x.Municipio == ReferenciaDemo.Municipio);
        var usadas = cota.Usadas;
        var nova = await c.Marcacoes.Realocar(Central, marcacao, new(pendente.Sugestoes[0].VagaId), default);

        var antiga = c.Repo.Consultar<Agendamento>().Single(x => x.Id == marcacao);
        Assert.Equal((SituacaoMarcacao.Desmarcada, Agendamento.OrigemRealocacao), (antiga.Situacao, antiga.Origem));
        Assert.Single(c.Repo.Consultar<Agendamento>(), x => x.Situacao == SituacaoMarcacao.Ativa); // nunca duas marcações ativas
        Assert.Equal(nova, c.Repo.Consultar<Agendamento>().Single(x => x.Situacao == SituacaoMarcacao.Ativa).Id);
        Assert.Equal(usadas, cota.Usadas); // RN07: cota ajustada (restitui e debita)
        Assert.Empty(await c.Marcacoes.Afetados(Central, default));
    }

    [Fact] // UC34 A1 e UC33 A1: sem vaga equivalente, volta à fila com origem "alteração de agenda"
    public async Task SemVagaEquivalenteVoltaAFila()
    {
        var c = Cenario();
        var agenda = await AgendaAceita(c, "2027-01-10T09:00");
        var marcacao = await Marcar(c, agenda);
        var alteracao = await c.Agendas.Alterar(Ue, agenda.Id, new(null, null, [agenda.Vagas[0].VagaId], "Reforma", true), default);
        var pendentes = Assert.Single(await c.Agendas.AlteracoesPendentes(Central, default));
        await c.Agendas.AprovarAlteracoes(Central, agenda.Id, new(pendentes.Agenda.Version, null), default);

        Assert.Empty(Assert.Single(await c.Marcacoes.Afetados(Central, default)).Sugestoes);
        await c.Marcacoes.DevolverAfetadoAFila(Central, marcacao, new(null), default);
        var antiga = c.Repo.Consultar<Agendamento>().Single(x => x.Id == marcacao);
        Assert.Equal(Agendamento.OrigemAlteracaoAgenda, antiga.Origem);
        Assert.True(c.Repo.Consultar<EntradaFila>().Single().Ativa);
        Assert.Equal(Estado.Autorizada, c.Repo.Consultar<Solicitacao>().Single().Estado);
        Assert.True(alteracao.Aplicada);
    }

    [Theory] // V27: cancelamento aprovado no UC18 avisa o Gestor GRAMB só se as cotas das Geres passarem da nova oferta
    [InlineData(3, true)]  // oferta 3 → 2, cotas 3: excedente de 1
    [InlineData(2, false)] // oferta 3 → 2, cotas 2: sem excedente
    public async Task CancelamentoAvisaGestorGrambQuandoCotasExcedemOferta(int cotaGeres, bool avisa)
    {
        var c = Cenario();
        var agenda = await AgendaAceita(c, "2027-01-10T09:00", "2027-01-11T09:00", "2027-01-12T09:00");
        var cota = new Cota(Guid.NewGuid(), c.Item.Id, ReferenciaDemo.Geres, null, Janeiro, cotaGeres);
        c.Repo.Adicionar(cota);
        await c.Agendas.Alterar(Ue, agenda.Id, new(null, null, [agenda.Vagas[0].VagaId], "Reforma da sala", false), default);
        var pendentes = Assert.Single(await c.Agendas.AlteracoesPendentes(Central, default));

        await c.Agendas.AprovarAlteracoes(Central, agenda.Id, new(pendentes.Agenda.Version, null), default);

        Assert.Equal(SituacaoVaga.Cancelada, c.Repo.Consultar<Vaga>().Single(x => x.Id == agenda.Vagas[0].VagaId).Situacao);
        Assert.Equal(cotaGeres, cota.Quantidade); // nenhuma cota é alterada
        var avisos = c.Repo.Consultar<Notificacao>().Where(x => x.Destino == Perfil.GestorGramb).ToArray();
        if (!avisos.Any()) { Assert.False(avisa); return; }
        Assert.True(avisa);
        var aviso = Assert.Single(avisos);
        Assert.Contains("Cardiologia", aviso.Mensagem);
        Assert.Contains("oferta atual é de 2", aviso.Mensagem);
        Assert.Contains("excedente de 1", aviso.Mensagem);
    }

    [Fact] // UC18 A1: devolução da alteração não muda as vagas
    public async Task AlteracaoDevolvidaNaoMudaVagas()
    {
        var c = Cenario();
        var agenda = await AgendaAceita(c, "2027-01-10T09:00");
        await c.Agendas.Alterar(Ue, agenda.Id, new(["2027-01-20T09:00"], null, null, "Mais oferta", false), default);
        var pendentes = Assert.Single(await c.Agendas.AlteracoesPendentes(Central, default));
        await c.Agendas.DevolverAlteracoes(Central, agenda.Id, new(pendentes.Agenda.Version, "Horário sem médico"), default);
        Assert.Single(c.Repo.Consultar<Vaga>());
        Assert.All(c.Repo.Consultar<AlteracaoAgenda>(), x => Assert.Equal(StatusAlteracao.Devolvida, x.Status));
    }
}
