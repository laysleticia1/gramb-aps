using Gramb.Domain;

namespace Gramb.Application;

public sealed record VagaSugeridaDto(Guid VagaId, DateTimeOffset Horario, string Unidade);
public sealed record RealocacaoPendenteDto(Guid AgendamentoId, string Paciente, string Municipio, string Item, string Unidade,
    DateTimeOffset HorarioAnterior, VagaSugeridaDto[] Sugestoes);
public sealed record RealocarCmd(Guid VagaId);
public sealed record DevolucaoFilaCmd(string? Motivo);

/// <summary>UC34 Realocar pacientes (Arquitetura 5.3: MarcacaoService.realocar), operado pela Central.</summary>
public sealed partial class MarcacaoService
{
    public const int Sugestoes = 5;

    /// <summary>UC34 passos 1–2: afetados por alteração de agenda (UC18) com vagas equivalentes por item e proximidade.</summary>
    public async Task<RealocacaoPendenteDto[]> Afetados(Sessao sessao, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.OperadorCentral);
        var agora = relogio.GetUtcNow();
        var afetados = (from marcacao in repo.Consultar<Agendamento>()
                        join vaga in repo.Consultar<Vaga>() on marcacao.VagaId equals vaga.Id
                        join agenda in repo.Consultar<Agenda>() on vaga.AgendaId equals agenda.Id
                        join solicitacao in repo.Consultar<Solicitacao>() on marcacao.SolicitacaoId equals solicitacao.Id
                        join paciente in repo.Consultar<Paciente>() on solicitacao.PacienteId equals paciente.Id
                        join item in repo.Consultar<ItemAgendamento>() on agenda.ItemId equals item.Id
                        where marcacao.AguardandoRealocacao && marcacao.Situacao == SituacaoMarcacao.Ativa
                        select new { marcacao.Id, Paciente = paciente.Nome, solicitacao.Municipio, Item = item.Nome, agenda.ItemId,
                            agenda.Unidade, vaga.Horario }).ToArray();
        var livres = (from vaga in repo.Consultar<Vaga>()
                      join agenda in repo.Consultar<Agenda>() on vaga.AgendaId equals agenda.Id
                      where agenda.Status == StatusAgenda.Aceita && vaga.Situacao == SituacaoVaga.Disponivel && !vaga.Ocupada &&
                            vaga.Horario > agora
                      select new { vaga.Id, vaga.Horario, agenda.ItemId, agenda.Unidade }).ToArray();
        var resultado = afetados.Select(a => new RealocacaoPendenteDto(a.Id, a.Paciente, a.Municipio, a.Item, a.Unidade, a.Horario,
            livres.Where(v => v.ItemId == a.ItemId)
                .OrderBy(v => v.Unidade == a.Unidade ? 0 : 1).ThenBy(v => Math.Abs((v.Horario - a.Horario).TotalMinutes))
                .Take(Sugestoes).Select(v => new VagaSugeridaDto(v.Id, v.Horario, v.Unidade)).ToArray())).ToArray();
        foreach (var afetado in resultado) auditoria.Registrar(sessao.Login, "Consultar paciente para realocação", afetado.AgendamentoId);
        await repo.Salvar(ct);
        return resultado;
    }

    /// <summary>
    /// UC34 passos 3–6: valida cota (RN07) e disponibilidade (E1); encerra a marcação anterior e reabre a vaga antiga (RN10);
    /// registra a nova marcação, ajusta as cotas e atualiza o CMCE (E2 pendente). Nenhum paciente fica com duas marcações ativas.
    /// </summary>
    public async Task<Guid> Realocar(Sessao sessao, Guid id, RealocarCmd cmd, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.OperadorCentral);
        var anterior = Obter<Agendamento>(repo.Consultar<Agendamento>().Where(x => x.Id == id));
        if (!anterior.AguardandoRealocacao || anterior.Situacao != SituacaoMarcacao.Ativa)
            throw new RegraException("Essa marcação não está aguardando realocação.");
        var solicitacao = Obter<Solicitacao>(repo.Consultar<Solicitacao>().Where(x => x.Id == anterior.SolicitacaoId));
        var vagaAnterior = Obter<Vaga>(repo.Consultar<Vaga>().Where(x => x.Id == anterior.VagaId));
        var cotaAnterior = Obter<Cota>(repo.Consultar<Cota>().Where(x => x.Id == anterior.CotaId));
        var vaga = repo.Consultar<Vaga>().SingleOrDefault(x => x.Id == cmd.VagaId);
        var agenda = vaga is null ? null : repo.Consultar<Agenda>().SingleOrDefault(x => x.Id == vaga.AgendaId);
        var agora = relogio.GetUtcNow();
        if (vaga is null || agenda is null || !vaga.Livre || vaga.Horario <= agora || agenda.Status != StatusAgenda.Aceita ||
            agenda.ItemId != solicitacao.ItemId)
            throw new RegraException("Vaga indisponível. As sugestões foram recarregadas."); // E1
        var cota = repo.Consultar<Cota>().SingleOrDefault(x => x.ItemId == agenda.ItemId && x.Competencia == agenda.Competencia &&
            x.Geres == agenda.Geres && x.Municipio == solicitacao.Municipio)
            ?? throw new RegraException("O município não tem cota para essa vaga (RN07). Escolha outra vaga ou devolva à fila.");
        var nova = new Agendamento(Guid.NewGuid(), solicitacao.Id, vaga.Id, cota.Id);

        await repo.Transacao(async () =>
        {
            anterior.Encerrar(Agendamento.OrigemRealocacao, "Realocado por alteração de agenda.");
            vagaAnterior.Liberar();
            cotaAnterior.Restituir();
            repo.Adicionar(new OutboxSync(Guid.NewGuid(), anterior.Id, "desmarcar", agora));
            await repo.Salvar(ct); // a marcação anterior é encerrada antes da nova (índice único por solicitação)
            vaga.Ocupar();
            cota.Debitar();
            repo.Adicionar(nova);
            repo.Adicionar(new OutboxSync(Guid.NewGuid(), nova.Id, "marcar", agora));
            auditoria.Registrar(sessao.Login, "Realocar paciente", nova.Id, $"marcação {anterior.Id} em {vagaAnterior.Horario:u}",
                $"marcação {nova.Id} em {vaga.Horario:u}");
            notificacoes.Notificar(Perfil.OperadorSms, solicitacao.Municipio, "Paciente realocado",
                $"Marcação remarcada por alteração de agenda: novo horário {TimeZoneInfo.ConvertTime(vaga.Horario, parametros.Fuso):dd/MM/yyyy HH:mm} " +
                $"em {agenda.Unidade}. O novo comprovante está disponível.");
            await repo.Salvar(ct);
        }, ct);
        return nova.Id;
    }

    /// <summary>UC34 A1: sem vaga equivalente, a Central devolve o paciente à fila com a prioridade original (UC33 A1, UC30).</summary>
    public async Task DevolverAfetadoAFila(Sessao sessao, Guid id, DevolucaoFilaCmd cmd, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.OperadorCentral);
        var marcacao = Obter<Agendamento>(repo.Consultar<Agendamento>().Where(x => x.Id == id));
        if (!marcacao.AguardandoRealocacao) throw new RegraException("Essa marcação não está aguardando realocação.");
        var solicitacao = Obter<Solicitacao>(repo.Consultar<Solicitacao>().Where(x => x.Id == marcacao.SolicitacaoId));
        var motivo = string.IsNullOrWhiteSpace(cmd.Motivo) ? "Sem vaga equivalente após alteração de agenda." : cmd.Motivo.Trim();
        DevolverAFila(sessao.Login, marcacao, solicitacao, motivo, Agendamento.OrigemAlteracaoAgenda);
        notificacoes.Notificar(Perfil.OperadorSms, solicitacao.Municipio, "Paciente devolvido à fila",
            "Uma marcação cancelada por alteração de agenda voltou à fila com a data de autorização original.");
        await repo.Salvar(ct);
    }
}
