using System.Globalization;
using Gramb.Domain;

namespace Gramb.Application;

public sealed record VagaDto(Guid Id, DateTimeOffset Horario, bool Ocupada, Guid ItemId, string Item, string Unidade);
public sealed record HorarioDto(Guid VagaId, DateTimeOffset Horario, SituacaoVaga Situacao, bool Ocupada, string? Paciente);
public sealed record AgendaDto(Guid Id, Guid ItemId, string Item, DateOnly Competencia, string Unidade, string Geres, StatusAgenda Status,
    string? Autor, DateTimeOffset? EnviadaEm, string? Motivo, long Version, HorarioDto[] Vagas, SituacaoSync? Sincronizacao,
    int AlteracoesPendentes);
public sealed record ElaboracaoDto(AgendaDto? Agenda, string[] SugestaoMesAnterior);
/// <summary>Horários em hora local ("yyyy-MM-ddTHH:mm"), convertidos pelo fuso configurado.</summary>
public sealed record ElaborarAgendaCmd(Guid ItemId, DateOnly Competencia, string[] Horarios, bool Enviar);
public sealed record NovoHorarioCmd(Guid VagaId, string Horario);
public sealed record AlterarAgendaCmd(string[]? Incluir, NovoHorarioCmd[]? Alterar, Guid[]? Cancelar, string? Motivo, bool ConfirmarImpacto);
public sealed record AfetadoDto(Guid AgendamentoId, Guid VagaId, string Paciente, string Municipio, DateTimeOffset Horario);
public sealed record ImpactoDto(bool Aplicada, bool PendenteDeConferencia, AfetadoDto[] Afetados);
public sealed record AlteracaoDto(Guid Id, TipoAlteracao Tipo, DateTimeOffset? HorarioAnterior, DateTimeOffset? HorarioNovo,
    string Motivo, string Autor, DateTimeOffset CriadaEm);
public sealed record AlteracoesAgendaDto(AgendaDto Agenda, AlteracaoDto[] Alteracoes, AfetadoDto[] Afetados);
public sealed record DecisaoAgendaCmd(long Version, string? Motivo);

/// <summary>Controle das agendas (Arquitetura 5.3: AgendaService) — UC15 a UC18, com RN12 (agenda mensal).</summary>
public sealed class AgendaService(IRepositorio repo, EscopoPolicy escopo, AuditoriaService auditoria, NotificacaoService notificacoes,
    ParametroService parametros, TimeProvider relogio)
{
    /// <summary>Vagas das agendas aceitas (consulta e marcação); com apenasLivres, só disponíveis, desocupadas e futuras.</summary>
    public VagaDto[] Listar(bool apenasLivres)
    {
        var agora = relogio.GetUtcNow();
        return (from vaga in repo.Consultar<Vaga>()
                join agenda in repo.Consultar<Agenda>() on vaga.AgendaId equals agenda.Id
                join item in repo.Consultar<ItemAgendamento>() on agenda.ItemId equals item.Id
                where agenda.Status == StatusAgenda.Aceita && vaga.Situacao == SituacaoVaga.Disponivel &&
                      (!apenasLivres || (!vaga.Ocupada && vaga.Horario > agora))
                orderby vaga.Horario
                select new VagaDto(vaga.Id, vaga.Horario, vaga.Ocupada, agenda.ItemId, item.Nome, agenda.Unidade)).ToArray();
    }

    // ---------- UC15 Elaborar agenda (Operador da UE) ----------

    /// <summary>UC15 passo 2: modelo da agenda da unidade; A1: horários do mês anterior trazidos para a nova competência.</summary>
    public ElaboracaoDto Modelo(Sessao sessao, Guid item, DateOnly competencia)
    {
        escopo.Exigir(sessao, Perfil.OperadorUe);
        var agenda = repo.Consultar<Agenda>().SingleOrDefault(x => x.ItemId == item && x.Competencia == competencia && x.Unidade == sessao.Territorio);
        var anterior = repo.Consultar<Agenda>().SingleOrDefault(x => x.ItemId == item && x.Competencia == competencia.AddMonths(-1) &&
            x.Unidade == sessao.Territorio);
        var sugestao = anterior is null ? [] : repo.Consultar<Vaga>()
            .Where(x => x.AgendaId == anterior.Id && x.Situacao != SituacaoVaga.Cancelada).Select(x => x.Horario).ToArray()
            .Select(h => TimeZoneInfo.ConvertTime(h, parametros.Fuso))
            .Where(h => h.Day <= DateTime.DaysInMonth(competencia.Year, competencia.Month))
            .Select(h => new DateTime(competencia.Year, competencia.Month, h.Day, h.Hour, h.Minute, 0).ToString("yyyy-MM-ddTHH:mm"))
            .Order().ToArray();
        return new(agenda is null ? null : Dto(agenda), sugestao);
    }

    /// <summary>UC15: grava as vagas propostas (A2 rascunho) ou envia à Central (passo 6), validando duplicidade e competência (E1).</summary>
    public async Task<AgendaDto> Elaborar(Sessao sessao, ElaborarAgendaCmd cmd, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.OperadorUe);
        var unidade = sessao.Territorio ?? throw new UnauthorizedAccessException();
        if (!repo.Consultar<ItemAgendamento>().Any(x => x.Id == cmd.ItemId)) throw new RegraException("Item de agendamento inválido.");
        if (cmd.Competencia.Day != 1) throw new RegraException("Escolha a competência (mês) da agenda.");
        var horarios = Horarios(cmd.Horarios, cmd.Competencia, []);
        if (cmd.Enviar && horarios.Length == 0) throw new RegraException("Informe ao menos uma vaga antes de enviar.");
        var agenda = repo.Consultar<Agenda>().SingleOrDefault(x => x.ItemId == cmd.ItemId && x.Competencia == cmd.Competencia && x.Unidade == unidade);
        if (agenda is not null && !agenda.Editavel)
            throw new RegraException("Esta agenda já foi enviada; use Atualizar agenda (UC16).");
        var agora = relogio.GetUtcNow();

        await repo.Transacao(async () =>
        {
            if (agenda is null)
            {
                var geres = ReferenciaDemo.GeresDaUnidade.GetValueOrDefault(unidade)
                    ?? throw new RegraException("Unidade sem Geres cadastrada.");
                agenda = Agenda.Elaborar(cmd.ItemId, cmd.Competencia, unidade, geres, sessao.Login);
                repo.Adicionar(agenda);
            }
            else
            {
                foreach (var vaga in repo.Consultar<Vaga>().Where(x => x.AgendaId == agenda.Id).ToArray()) repo.Remover(vaga);
            }
            await repo.Salvar(ct);
            foreach (var horario in horarios) repo.Adicionar(Vaga.Propor(agenda.Id, horario));
            if (cmd.Enviar)
            {
                agenda.Enviar(sessao.Login, agora);
                notificacoes.Notificar(Perfil.OperadorCentral, null, "Agenda enviada",
                    $"{unidade} enviou a agenda de {cmd.Competencia:MM/yyyy} com {horarios.Length} vaga(s) para conferência (UC17).");
            }
            auditoria.Registrar(sessao.Login, cmd.Enviar ? "Enviar agenda" : "Salvar rascunho de agenda", agenda.Id, null,
                $"{horarios.Length} vaga(s); {agenda.Status}");
            await repo.Salvar(ct); // E2: falha aqui desfaz a transação e a agenda permanece como estava
        }, ct);
        return Dto(agenda!);
    }

    public AgendaDto[] DaUnidade(Sessao sessao)
    {
        escopo.Exigir(sessao, Perfil.OperadorUe);
        return repo.Consultar<Agenda>().Where(x => x.Unidade == sessao.Territorio).OrderByDescending(x => x.Competencia).ToArray()
            .Select(Dto).ToArray();
    }

    // ---------- UC16 Atualizar agenda (Operador da UE) ----------

    /// <summary>
    /// UC16: inclui, altera ou cancela vagas com motivo (E1). Pacientes marcados atingidos são listados e exigem confirmação (A3).
    /// Agenda aceita: a alteração fica pendente até a Central aprovar (UC18) [validar V04]. Agenda só enviada: vale na hora.
    /// </summary>
    public async Task<ImpactoDto> Alterar(Sessao sessao, Guid agendaId, AlterarAgendaCmd cmd, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.OperadorUe);
        var agenda = repo.Consultar<Agenda>().SingleOrDefault(x => x.Id == agendaId && x.Unidade == sessao.Territorio)
            ?? throw new RegraException("Agenda indisponível na sua unidade.");
        if (agenda.Status is not (StatusAgenda.Enviada or StatusAgenda.Aceita))
            throw new RegraException("Só agendas enviadas ou aceitas são atualizadas; edite o rascunho na elaboração (UC15).");
        if (string.IsNullOrWhiteSpace(cmd.Motivo)) throw new RegraException("Informe o motivo da alteração."); // E1
        var vagas = repo.Consultar<Vaga>().Where(x => x.AgendaId == agenda.Id).ToArray();
        var alterar = cmd.Alterar ?? [];
        var cancelar = cmd.Cancelar ?? [];
        var tocadas = alterar.Select(x => x.VagaId).Concat(cancelar).ToArray();
        if (tocadas.Distinct().Count() != tocadas.Length) throw new RegraException("A mesma vaga aparece em mais de uma alteração.");
        if (tocadas.Any(id => vagas.All(v => v.Id != id || v.Situacao == SituacaoVaga.Cancelada)))
            throw new RegraException("Há vaga inexistente ou já cancelada na alteração.");
        var existentes = vagas.Select(x => x.Horario).ToHashSet();
        var incluir = Horarios(cmd.Incluir ?? [], agenda.Competencia, existentes);
        var novos = Horarios(alterar.Select(x => x.Horario).ToArray(), agenda.Competencia, existentes.Concat(incluir).ToHashSet());
        if (incluir.Length + novos.Length + cancelar.Length == 0) throw new RegraException("Nenhuma alteração informada.");

        var afetados = Afetados(tocadas);
        if (afetados.Length > 0 && !cmd.ConfirmarImpacto) return new(false, false, afetados); // A3: nada muda sem confirmação

        var agora = relogio.GetUtcNow();
        var motivo = cmd.Motivo.Trim();
        var registros = incluir.Select(h => new AlteracaoAgenda(Guid.NewGuid(), agenda.Id, TipoAlteracao.Inclusao, null, null, h, motivo, sessao.Login, agora))
            .Concat(alterar.Select((x, i) => new AlteracaoAgenda(Guid.NewGuid(), agenda.Id, TipoAlteracao.Alteracao, x.VagaId,
                vagas.Single(v => v.Id == x.VagaId).Horario, novos[i], motivo, sessao.Login, agora)))
            .Concat(cancelar.Select(id => new AlteracaoAgenda(Guid.NewGuid(), agenda.Id, TipoAlteracao.Cancelamento, id,
                vagas.Single(v => v.Id == id).Horario, null, motivo, sessao.Login, agora))).ToArray();

        var direta = agenda.Status == StatusAgenda.Enviada;
        await repo.Transacao(async () =>
        {
            foreach (var registro in registros) repo.Adicionar(registro);
            if (direta)
            {
                // Agenda ainda não conferida: as vagas são só propostas e não têm pacientes; a Central confere tudo no UC17.
                foreach (var registro in registros.Where(x => x.VagaId is not null)) repo.Remover(vagas.Single(v => v.Id == registro.VagaId));
                await repo.Salvar(ct);
                foreach (var registro in registros.Where(x => x.HorarioNovo is not null)) repo.Adicionar(Vaga.Propor(agenda.Id, registro.HorarioNovo!.Value));
                foreach (var registro in registros) registro.Aprovar(sessao.Login, agora);
            }
            else
            {
                notificacoes.Notificar(Perfil.OperadorCentral, null, "Alteração de agenda",
                    $"{agenda.Unidade} alterou a agenda de {agenda.Competencia:MM/yyyy}: {registros.Length} mudança(s)" +
                    (afetados.Length > 0 ? $", {afetados.Length} paciente(s) afetado(s)." : ".") + " Confira no UC18.");
            }
            agenda.SinalizarAlteracao();
            auditoria.Registrar(sessao.Login, "Atualizar agenda", agenda.Id, null,
                $"{incluir.Length} inclusão(ões), {novos.Length} alteração(ões), {cancelar.Length} cancelamento(s); motivo: {motivo}");
            await repo.Salvar(ct); // E2: em falha, a agenda anterior permanece
        }, ct);
        return new(true, !direta, afetados);
    }

    // ---------- UC17 Registrar agenda na regulação (Operador da Central) ----------

    public AgendaDto[] Enviadas(Sessao sessao)
    {
        escopo.Exigir(sessao, Perfil.OperadorCentral);
        return repo.Consultar<Agenda>().Where(x => x.Status == StatusAgenda.Enviada)
            .OrderBy(x => x.Unidade).ThenBy(x => x.Competencia).ToArray().Select(Dto).ToArray();
    }

    /// <summary>UC17: aceitar cria as vagas disponíveis (passo 5) e registra no CMCE pelo Outbox; CMCE fora fica pendente (E1, P-C01).</summary>
    public async Task<AgendaDto> Aceitar(Sessao sessao, Guid id, DecisaoAgendaCmd cmd, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.OperadorCentral);
        var agenda = Conferir(id, cmd.Version);
        agenda.Aceitar();
        foreach (var vaga in repo.Consultar<Vaga>().Where(x => x.AgendaId == id && x.Situacao == SituacaoVaga.Proposta).ToArray())
            vaga.Disponibilizar();
        var agora = relogio.GetUtcNow();
        repo.Adicionar(new OutboxSync(Guid.NewGuid(), agenda.Id, "registrarAgenda", agora));
        notificacoes.Notificar(Perfil.OperadorUe, agenda.Unidade, "Agenda aceita",
            $"A agenda de {agenda.Competencia:MM/yyyy} foi aceita pela Central e as vagas estão disponíveis.");
        auditoria.Registrar(sessao.Login, "Aceitar agenda", agenda.Id, StatusAgenda.Enviada.ToString(), StatusAgenda.Aceita.ToString());
        await repo.Salvar(ct); // E2: falha ao criar as vagas não grava nada
        return Dto(agenda);
    }

    /// <summary>UC17 A1: devolve à unidade com motivo (RF28).</summary>
    public async Task<AgendaDto> Devolver(Sessao sessao, Guid id, DecisaoAgendaCmd cmd, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.OperadorCentral);
        var agenda = Conferir(id, cmd.Version);
        agenda.Devolver(cmd.Motivo ?? "");
        notificacoes.Notificar(Perfil.OperadorUe, agenda.Unidade, "Agenda devolvida",
            $"A agenda de {agenda.Competencia:MM/yyyy} foi devolvida: {agenda.Motivo}");
        auditoria.Registrar(sessao.Login, "Devolver agenda", agenda.Id, StatusAgenda.Enviada.ToString(), $"Devolvida: {agenda.Motivo}");
        await repo.Salvar(ct);
        return Dto(agenda);
    }

    // ---------- UC18 Registrar atualizações das agendas (Operador da Central) ----------

    /// <summary>UC18 passo 2: alterações pendentes, motivo e pacientes marcados afetados (acesso registrado, RNF14).</summary>
    public async Task<AlteracoesAgendaDto[]> AlteracoesPendentes(Sessao sessao, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.OperadorCentral);
        var pendentes = repo.Consultar<AlteracaoAgenda>().Where(x => x.Status == StatusAlteracao.Pendente).ToArray();
        var resultado = pendentes.GroupBy(x => x.AgendaId).Select(g =>
        {
            var agenda = repo.Consultar<Agenda>().Single(x => x.Id == g.Key);
            var afetados = Afetados(g.Where(x => x.VagaId is not null).Select(x => x.VagaId!.Value).ToArray());
            return new AlteracoesAgendaDto(Dto(agenda), g.OrderBy(x => x.CriadaEm).Select(x => new AlteracaoDto(x.Id, x.Tipo,
                x.HorarioAnterior, x.HorarioNovo, x.Motivo, x.Autor, x.CriadaEm)).ToArray(), afetados);
        }).ToArray();
        foreach (var afetado in resultado.SelectMany(x => x.Afetados))
            auditoria.Registrar(sessao.Login, "Consultar paciente afetado", afetado.AgendamentoId);
        await repo.Salvar(ct);
        return resultado;
    }

    /// <summary>
    /// UC18 passo 5: aprova, atualiza as vagas e sincroniza o CMCE (E1 pendente). Vaga cancelada ou alterada com paciente
    /// coloca a marcação em realocação (UC34, RN12). E2: agenda alterada desde a abertura pede nova conferência.
    /// </summary>
    public async Task<AfetadoDto[]> AprovarAlteracoes(Sessao sessao, Guid agendaId, DecisaoAgendaCmd cmd, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.OperadorCentral);
        var agenda = Versao(agendaId, cmd.Version);
        var pendentes = repo.Consultar<AlteracaoAgenda>().Where(x => x.AgendaId == agendaId && x.Status == StatusAlteracao.Pendente)
            .ToArray().OrderBy(x => x.CriadaEm).ToArray();
        if (pendentes.Length == 0) throw new RegraException("Não há alterações pendentes nessa agenda.");
        var afetados = Afetados(pendentes.Where(x => x.VagaId is not null).Select(x => x.VagaId!.Value).ToArray());
        var agora = relogio.GetUtcNow();
        // V27: a oferta é lida antes das mudanças (estado gravado) e ajustada pelo que esta aprovação cancela ou cria.
        var ofertaAntes = repo.Oferta(agenda.ItemId, agenda.Competencia);
        var (canceladas, criadas) = (0, 0);
        foreach (var alteracao in pendentes)
        {
            if (alteracao.VagaId is { } vagaId)
            {
                var vaga = repo.Consultar<Vaga>().Single(x => x.Id == vagaId);
                if (vaga.Situacao == SituacaoVaga.Disponivel) canceladas++;
                vaga.Cancelar();
                foreach (var marcacao in repo.Consultar<Agendamento>().Where(x => x.VagaId == vagaId && x.Situacao == SituacaoMarcacao.Ativa))
                    marcacao.AguardandoRealocacao = true;
            }
            if (alteracao.HorarioNovo is { } horario) // A2: aumenta a oferta
            {
                repo.Adicionar(new Vaga(Guid.NewGuid(), agendaId, horario));
                criadas++;
            }
            alteracao.Aprovar(sessao.Login, agora);
        }
        if (canceladas > 0 && agenda.Status == StatusAgenda.Aceita)
            AvisarOfertaAbaixoDasCotas(agenda, ofertaAntes - canceladas + criadas);
        agenda.SinalizarAlteracao();
        repo.Adicionar(new OutboxSync(Guid.NewGuid(), agenda.Id, "atualizarAgenda", agora));
        notificacoes.Notificar(Perfil.OperadorUe, agenda.Unidade, "Alteração de agenda aprovada",
            $"As alterações da agenda de {agenda.Competencia:MM/yyyy} foram aprovadas pela Central.");
        foreach (var municipio in afetados.Select(x => x.Municipio).Distinct()) // RN12: a secretaria é avisada antes de valer
            notificacoes.Notificar(Perfil.OperadorSms, municipio, "Pacientes afetados por alteração de agenda",
                $"{afetados.Count(x => x.Municipio == municipio)} marcação(ões) de {agenda.Unidade} serão realocadas pela Central (UC34).");
        auditoria.Registrar(sessao.Login, "Aprovar alteração de agenda", agenda.Id, null,
            $"{pendentes.Length} alteração(ões); {afetados.Length} paciente(s) para realocação");
        await repo.Salvar(ct);
        return afetados;
    }

    /// <summary>UC18 A1: devolve a alteração à unidade com motivo, sem alterar as vagas.</summary>
    public async Task DevolverAlteracoes(Sessao sessao, Guid agendaId, DecisaoAgendaCmd cmd, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.OperadorCentral);
        var agenda = Versao(agendaId, cmd.Version);
        var pendentes = repo.Consultar<AlteracaoAgenda>().Where(x => x.AgendaId == agendaId && x.Status == StatusAlteracao.Pendente).ToArray();
        if (pendentes.Length == 0) throw new RegraException("Não há alterações pendentes nessa agenda.");
        var agora = relogio.GetUtcNow();
        foreach (var alteracao in pendentes) alteracao.Devolver(sessao.Login, agora, cmd.Motivo ?? "");
        agenda.SinalizarAlteracao();
        notificacoes.Notificar(Perfil.OperadorUe, agenda.Unidade, "Alteração de agenda devolvida",
            $"As alterações da agenda de {agenda.Competencia:MM/yyyy} foram devolvidas: {cmd.Motivo!.Trim()}");
        auditoria.Registrar(sessao.Login, "Devolver alteração de agenda", agenda.Id, null, cmd.Motivo.Trim());
        await repo.Salvar(ct);
    }

    // ---------- apoio ----------

    /// <summary>
    /// V27: se o cancelamento deixou a soma das cotas das Geres acima da nova oferta, avisa o Gestor GRAMB (UC19).
    /// Só avisa: nenhuma cota é alterada e a RN07 continua sendo aplicada na liberação e na distribuição.
    /// </summary>
    private void AvisarOfertaAbaixoDasCotas(Agenda agenda, int oferta)
    {
        var cotas = repo.CotasDasGeres(agenda.ItemId, agenda.Competencia);
        if (cotas <= oferta) return;
        var item = repo.Consultar<ItemAgendamento>().Where(x => x.Id == agenda.ItemId).Select(x => x.Nome).FirstOrDefault() ?? "Item";
        notificacoes.Notificar(Perfil.GestorGramb, null, "Oferta abaixo das cotas liberadas",
            $"{item} ({agenda.Competencia:MM/yyyy}): após alteração da agenda de {agenda.Unidade}, a oferta atual é de {oferta} vaga(s) " +
            $"e as cotas das Geres somam {cotas}; excedente de {cotas - oferta} vaga(s). Revise as cotas (UC19 e UC20).");
    }

    private Agenda Conferir(Guid id, long version)
    {
        var agenda = Versao(id, version);
        if (agenda.Status != StatusAgenda.Enviada) throw new RegraException("A agenda não está aguardando conferência.");
        return agenda;
    }

    /// <summary>UC18 E2 / EX05: se a agenda mudou desde a abertura, a Central precisa conferir de novo.</summary>
    private Agenda Versao(Guid id, long version)
    {
        var agenda = repo.Consultar<Agenda>().SingleOrDefault(x => x.Id == id) ?? throw new RegraException("Agenda não encontrada.");
        if (agenda.Version != version)
            throw new RegraException("A agenda foi alterada desde que você a abriu. Confira novamente antes de decidir.");
        return agenda;
    }

    /// <summary>UC15 E1: valida cada linha (formato, competência e duplicidade) e aponta a linha com problema.</summary>
    private DateTimeOffset[] Horarios(string[] linhas, DateOnly competencia, IReadOnlyCollection<DateTimeOffset> existentes)
    {
        var resultado = new List<DateTimeOffset>();
        for (var i = 0; i < linhas.Length; i++)
        {
            if (!DateTime.TryParseExact(linhas[i], ["yyyy-MM-ddTHH:mm", "yyyy-MM-ddTHH:mm:ss"], CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var local))
                throw new RegraException($"Linha {i + 1}: horário inválido.");
            if (local.Year != competencia.Year || local.Month != competencia.Month)
                throw new RegraException($"Linha {i + 1}: data fora da competência {competencia:MM/yyyy}.");
            var horario = new DateTimeOffset(local, parametros.Fuso.GetUtcOffset(local)).ToUniversalTime();
            if (existentes.Contains(horario) || resultado.Contains(horario))
                throw new RegraException($"Linha {i + 1}: vaga duplicada ({local:dd/MM HH:mm}).");
            resultado.Add(horario);
        }
        return [.. resultado];
    }

    private AfetadoDto[] Afetados(Guid[] vagas) =>
        (from marcacao in repo.Consultar<Agendamento>()
         join vaga in repo.Consultar<Vaga>() on marcacao.VagaId equals vaga.Id
         join solicitacao in repo.Consultar<Solicitacao>() on marcacao.SolicitacaoId equals solicitacao.Id
         join paciente in repo.Consultar<Paciente>() on solicitacao.PacienteId equals paciente.Id
         where vagas.Contains(vaga.Id) && marcacao.Situacao == SituacaoMarcacao.Ativa
         select new AfetadoDto(marcacao.Id, vaga.Id, paciente.Nome, solicitacao.Municipio, vaga.Horario)).ToArray();

    private AgendaDto Dto(Agenda agenda)
    {
        var item = repo.Consultar<ItemAgendamento>().Where(x => x.Id == agenda.ItemId).Select(x => x.Nome).FirstOrDefault() ?? "—";
        var vagas = (from vaga in repo.Consultar<Vaga>().Where(x => x.AgendaId == agenda.Id)
                     select new { vaga.Id, vaga.Horario, vaga.Situacao, vaga.Ocupada }).ToArray().OrderBy(x => x.Horario).ToArray();
        var ids = vagas.Select(x => x.Id).ToArray();
        var pacientes = (from marcacao in repo.Consultar<Agendamento>()
                         join solicitacao in repo.Consultar<Solicitacao>() on marcacao.SolicitacaoId equals solicitacao.Id
                         join paciente in repo.Consultar<Paciente>() on solicitacao.PacienteId equals paciente.Id
                         where ids.Contains(marcacao.VagaId) && marcacao.Situacao == SituacaoMarcacao.Ativa
                         select new { marcacao.VagaId, paciente.Nome }).ToArray();
        var sync = repo.Consultar<OutboxSync>().Where(x => x.AlvoId == agenda.Id).OrderByDescending(x => x.Inicial)
            .Select(x => (SituacaoSync?)x.Situacao).FirstOrDefault();
        var pendentes = repo.Consultar<AlteracaoAgenda>().Count(x => x.AgendaId == agenda.Id && x.Status == StatusAlteracao.Pendente);
        return new(agenda.Id, agenda.ItemId, item, agenda.Competencia, agenda.Unidade, agenda.Geres, agenda.Status, agenda.Autor,
            agenda.EnviadaEm, agenda.Motivo, agenda.Version,
            vagas.Select(v => new HorarioDto(v.Id, v.Horario, v.Situacao, v.Ocupada,
                pacientes.FirstOrDefault(p => p.VagaId == v.Id)?.Nome)).ToArray(), sync, pendentes);
    }
}
