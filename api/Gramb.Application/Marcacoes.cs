using Gramb.Domain;

namespace Gramb.Application;

public sealed class ComprovanteService(IRepositorio repo, EscopoPolicy escopo, AuditoriaService auditoria, ParametroService parametros)
{
    public async Task<ComprovanteDto[]> Listar(Sessao sessao, Guid? id, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.OperadorSms, Perfil.OperadorUe);
        var linhas = (from marcacao in repo.Consultar<Agendamento>()
                      join solicitacao in repo.Consultar<Solicitacao>() on marcacao.SolicitacaoId equals solicitacao.Id
                      join paciente in repo.Consultar<Paciente>() on solicitacao.PacienteId equals paciente.Id
                      join vaga in repo.Consultar<Vaga>() on marcacao.VagaId equals vaga.Id
                      join agenda in repo.Consultar<Agenda>() on vaga.AgendaId equals agenda.Id
                      join item in repo.Consultar<ItemAgendamento>() on agenda.ItemId equals item.Id
                      where (id == null || marcacao.Id == id) &&
                          (sessao.Perfil == Perfil.OperadorSms ? solicitacao.Municipio == sessao.Territorio
                              : agenda.Unidade == sessao.Territorio)
                      orderby vaga.Horario
                      select new ComprovanteDto(marcacao.Id, paciente.Nome, item.Nome, agenda.Unidade,
                          vaga.Horario, marcacao.Situacao,
                          // UC31 E3 / RNF07: estado da sincronização com o CMCE (último evento do Outbox).
                          repo.Consultar<OutboxSync>().Where(o => o.AlvoId == marcacao.Id)
                              .OrderByDescending(o => o.Inicial).Select(o => (SituacaoSync?)o.Situacao).FirstOrDefault(),
                          null, null))
                      .ToArray()
                      // UC32 passo 2 (RF44): endereço e orientações; sem endereço, a tela emite com aviso (E1).
                      .Select(x => x with { Endereco = ReferenciaDemo.EnderecoDaUnidade.GetValueOrDefault(x.Unidade),
                          Orientacoes = parametros.Valores.OrientacoesComprovante }).ToArray();
        foreach (var linha in linhas) auditoria.Registrar(sessao.Login, "Consultar marcação", linha.Id);
        await repo.Salvar(ct);
        return linhas;
    }
}

public sealed partial class MarcacaoService(IRepositorio repo, EscopoPolicy escopo, FilaService fila,
    ComprovanteService comprovante, AuditoriaService auditoria, NotificacaoService notificacoes, ParametroService parametros,
    TimeProvider relogio)
{
    public async Task<ComprovanteDto> Marcar(Sessao sessao, MarcacaoCmd cmd, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.OperadorSms);
        var solicitacao = Obter<Solicitacao>(repo.Consultar<Solicitacao>().Where(x => x.Id == cmd.SolicitacaoId));
        escopo.Municipio(sessao, solicitacao.Municipio);
        var entrada = Obter<EntradaFila>(repo.Consultar<EntradaFila>().Where(x => x.SolicitacaoId == solicitacao.Id && x.Ativa));
        var primeira = fila.Ordenar(repo.Consultar<EntradaFila>().Where(x => x.Ativa &&
            x.Municipio == solicitacao.Municipio && x.ItemId == solicitacao.ItemId)).First();
        if (primeira.Id != entrada.Id && string.IsNullOrWhiteSpace(cmd.Motivo))
            throw new RegraException("Justifique a marcação fora da ordem da fila.");
        var vaga = Obter<Vaga>(repo.Consultar<Vaga>().Where(x => x.Id == cmd.VagaId));
        var agenda = Obter<Agenda>(repo.Consultar<Agenda>().Where(x => x.Id == vaga.AgendaId));
        var agora = relogio.GetUtcNow();
        if (agenda.ItemId != solicitacao.ItemId || vaga.Horario <= agora)
            throw new RegraException("A vaga deve ser futura e corresponder ao item solicitado.");
        if (agenda.Status != StatusAgenda.Aceita) throw new RegraException("A agenda dessa vaga ainda não foi registrada pela Central (UC17).");
        var cota = repo.Consultar<Cota>().SingleOrDefault(x => x.ItemId == agenda.ItemId &&
            x.Competencia == agenda.Competencia && x.Geres == agenda.Geres && x.Municipio == solicitacao.Municipio)
            ?? throw new RegraException("Não há cota municipal para esse item e competência.");

        vaga.Ocupar();
        cota.Debitar();
        fila.Alterar(entrada, false);
        var marcacao = new Agendamento(Guid.NewGuid(), solicitacao.Id, vaga.Id, cota.Id);
        repo.Adicionar(marcacao);
        repo.Adicionar(solicitacao.Transitar(Estado.Marcada, sessao.Login, agora, cmd.Motivo?.Trim()));
        repo.Adicionar(new OutboxSync(Guid.NewGuid(), marcacao.Id, "marcar", agora));
        auditoria.Registrar(sessao.Login, "Marcar", marcacao.Id, Estado.Autorizada.ToString());
        await repo.Salvar(ct);
        return (await comprovante.Listar(sessao, marcacao.Id, ct)).Single();
    }

    public async Task Desmarcar(Sessao sessao, Guid id, string? motivo, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.OperadorSms);
        if (string.IsNullOrWhiteSpace(motivo)) throw new RegraException("Informe o motivo da desmarcação.");
        var marcacao = Obter<Agendamento>(repo.Consultar<Agendamento>().Where(x => x.Id == id));
        var solicitacao = Obter<Solicitacao>(repo.Consultar<Solicitacao>().Where(x => x.Id == marcacao.SolicitacaoId));
        escopo.Municipio(sessao, solicitacao.Municipio);
        DevolverAFila(sessao.Login, marcacao, solicitacao, motivo.Trim(), Agendamento.OrigemMunicipio);
        await repo.Salvar(ct);
    }

    /// <summary>
    /// UC33 (e UC34 A1): libera a vaga, restitui a cota e devolve o paciente à fila com a autorização original (RN10, UC30).
    /// A origem distingue a desmarcação do município da que vem de alteração de agenda (UC33 A1).
    /// </summary>
    internal void DevolverAFila(string autor, Agendamento marcacao, Solicitacao solicitacao, string motivo, string origem)
    {
        var vaga = Obter<Vaga>(repo.Consultar<Vaga>().Where(x => x.Id == marcacao.VagaId));
        var cota = Obter<Cota>(repo.Consultar<Cota>().Where(x => x.Id == marcacao.CotaId));
        var entrada = Obter<EntradaFila>(repo.Consultar<EntradaFila>().Where(x => x.SolicitacaoId == solicitacao.Id));
        var agora = relogio.GetUtcNow();

        marcacao.Encerrar(origem, motivo); // UC33 E1: marcação já atendida não é desmarcada
        vaga.Liberar();
        cota.Restituir();
        fila.Alterar(entrada, true);
        repo.Adicionar(solicitacao.Transitar(Estado.Autorizada, autor, agora, motivo));
        repo.Adicionar(new OutboxSync(Guid.NewGuid(), marcacao.Id, "desmarcar", agora));
        auditoria.Registrar(autor, origem == Agendamento.OrigemMunicipio ? "Desmarcar" : "Desmarcar por alteração de agenda",
            marcacao.Id, SituacaoMarcacao.Ativa.ToString(), $"{SituacaoMarcacao.Desmarcada}; origem: {origem}");
    }

    internal static T Obter<T>(IQueryable<T> consulta) where T : class =>
        consulta.SingleOrDefault() ?? throw new RegraException("Registro indisponível.");
}

public sealed record AtendimentoDto(Guid Id, string Paciente, string Item, DateTimeOffset Horario, SituacaoMarcacao Situacao,
    bool Automatico, string? Motivo, bool PodeCorrigir);
public sealed record RegistroAtendimentoCmd(Guid Id, bool Compareceu, string? Motivo);

/// <summary>UC35 e UC36. O ator Temporizador registra a falta automática após o prazo (RN11, P-C11, AD10).</summary>
public sealed class AtendimentoService(IRepositorio repo, EscopoPolicy escopo, AuditoriaService auditoria,
    ParametroService parametros, TimeProvider relogio)
{
    public const string Temporizador = "Temporizador";

    /// <summary>UC35 passo 1: marcações da unidade no dia escolhido (padrão: hoje).</summary>
    public async Task<AtendimentoDto[]> Listar(Sessao sessao, DateOnly? dia, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.OperadorUe);
        var agora = relogio.GetUtcNow();
        var data = dia ?? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(agora, parametros.Fuso).DateTime);
        var linhas = (from marcacao in repo.Consultar<Agendamento>()
                      join vaga in repo.Consultar<Vaga>() on marcacao.VagaId equals vaga.Id
                      join agenda in repo.Consultar<Agenda>() on vaga.AgendaId equals agenda.Id
                      join solicitacao in repo.Consultar<Solicitacao>() on marcacao.SolicitacaoId equals solicitacao.Id
                      join paciente in repo.Consultar<Paciente>() on solicitacao.PacienteId equals paciente.Id
                      join item in repo.Consultar<ItemAgendamento>() on agenda.ItemId equals item.Id
                      where agenda.Unidade == sessao.Territorio && marcacao.Situacao != SituacaoMarcacao.Desmarcada
                      select new { marcacao.Id, Paciente = paciente.Nome, Item = item.Nome, vaga.Horario, marcacao.Situacao })
            .ToArray()
            .Where(x => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(x.Horario, parametros.Fuso).DateTime) == data)
            .OrderBy(x => x.Horario).ToArray();
        var ids = linhas.Select(x => x.Id).ToArray();
        var registros = repo.Consultar<Atendimento>().Where(x => ids.Contains(x.AgendamentoId)).ToArray();
        foreach (var linha in linhas) auditoria.Registrar(sessao.Login, "Consultar marcação do dia", linha.Id);
        await repo.Salvar(ct);
        return linhas.Select(x =>
        {
            var registro = registros.FirstOrDefault(r => r.AgendamentoId == x.Id);
            return new AtendimentoDto(x.Id, x.Paciente, x.Item, x.Horario, x.Situacao, registro?.Automatico ?? false,
                registro?.Motivo, registro is { Automatico: true, Compareceu: false } &&
                    agora - registro.Instante <= parametros.PrazoCorrecaoFalta);
        }).ToArray();
    }

    public async Task Registrar(Sessao sessao, Guid id, bool compareceu, CancellationToken ct, string? motivo = null)
    {
        Aplicar(sessao, new(id, compareceu, motivo));
        await repo.Salvar(ct);
    }

    /// <summary>UC35 A1: registro em lote ao fim do dia; tudo ou nada (uma transação).</summary>
    public async Task<int> RegistrarLote(Sessao sessao, RegistroAtendimentoCmd[] registros, CancellationToken ct)
    {
        if (registros.Length == 0) throw new RegraException("Selecione ao menos uma marcação.");
        if (registros.Select(x => x.Id).Distinct().Count() != registros.Length)
            throw new RegraException("A mesma marcação aparece mais de uma vez no lote.");
        foreach (var registro in registros) Aplicar(sessao, registro);
        await repo.Salvar(ct);
        return registros.Length;
    }

    private void Aplicar(Sessao sessao, RegistroAtendimentoCmd cmd)
    {
        escopo.Exigir(sessao, Perfil.OperadorUe);
        var marcacao = MarcacaoService.Obter(repo.Consultar<Agendamento>().Where(x => x.Id == cmd.Id));
        var vaga = MarcacaoService.Obter(repo.Consultar<Vaga>().Where(x => x.Id == marcacao.VagaId));
        var agenda = MarcacaoService.Obter(repo.Consultar<Agenda>().Where(x => x.Id == vaga.AgendaId));
        if (agenda.Unidade != sessao.Territorio) throw new UnauthorizedAccessException();
        // UC35 E1 / UC36 E1: marcação já registrada (realizada ou falta) não aceita novo registro.
        if (marcacao.Situacao is SituacaoMarcacao.Realizada or SituacaoMarcacao.Faltou)
            throw new RegraException("Esta marcação já tem atendimento ou falta registrado.");
        if (marcacao.Situacao != SituacaoMarcacao.Ativa) throw new RegraException("A marcação não está ativa.");
        var agora = relogio.GetUtcNow();
        if (vaga.Horario > agora) throw new RegraException("O horário marcado ainda não chegou.");
        var solicitacao = MarcacaoService.Obter(repo.Consultar<Solicitacao>().Where(x => x.Id == marcacao.SolicitacaoId));
        var motivo = string.IsNullOrWhiteSpace(cmd.Motivo) ? null : cmd.Motivo.Trim();
        marcacao.Situacao = cmd.Compareceu ? SituacaoMarcacao.Realizada : SituacaoMarcacao.Faltou;
        repo.Adicionar(new Atendimento(Guid.NewGuid(), cmd.Id, cmd.Compareceu, agora, false, cmd.Compareceu ? null : motivo));
        repo.Adicionar(solicitacao.Transitar(cmd.Compareceu ? Estado.Realizada : Estado.Faltou, sessao.Login, agora,
            cmd.Compareceu ? null : motivo));
        auditoria.Registrar(sessao.Login, cmd.Compareceu ? "Registrar atendimento" : "Registrar não comparecimento", cmd.Id,
            SituacaoMarcacao.Ativa.ToString(), marcacao.Situacao.ToString());
    }

    /// <summary>UC36 A2: sem registro até o prazo após o horário marcado, o sistema registra a falta (RN11, P-C11).</summary>
    public async Task<int> RegistrarFaltasAutomaticas(CancellationToken ct)
    {
        var agora = relogio.GetUtcNow();
        var limite = agora - parametros.PrazoFaltaAutomatica;
        var vencidas = (from marcacao in repo.Consultar<Agendamento>()
                        join vaga in repo.Consultar<Vaga>() on marcacao.VagaId equals vaga.Id
                        where marcacao.Situacao == SituacaoMarcacao.Ativa && vaga.Horario <= limite
                        select marcacao).ToArray();
        foreach (var marcacao in vencidas)
        {
            var solicitacao = MarcacaoService.Obter(repo.Consultar<Solicitacao>().Where(x => x.Id == marcacao.SolicitacaoId));
            marcacao.Situacao = SituacaoMarcacao.Faltou;
            repo.Adicionar(new Atendimento(Guid.NewGuid(), marcacao.Id, false, agora, true,
                "Falta registrada automaticamente por ausência de registro no prazo."));
            repo.Adicionar(solicitacao.Transitar(Estado.Faltou, Temporizador, agora, "Falta automática (P-C11)."));
            auditoria.Registrar(Temporizador, "Registrar falta automática", marcacao.Id,
                SituacaoMarcacao.Ativa.ToString(), SituacaoMarcacao.Faltou.ToString());
        }
        if (vencidas.Length > 0) await repo.Salvar(ct);
        return vencidas.Length;
    }

    /// <summary>UC36 A2 + P-C11: a unidade corrige a falta automática dentro do prazo [validar RN06].</summary>
    public async Task CorrigirFalta(Sessao sessao, Guid id, string? motivo, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.OperadorUe);
        var marcacao = MarcacaoService.Obter(repo.Consultar<Agendamento>().Where(x => x.Id == id));
        var vaga = MarcacaoService.Obter(repo.Consultar<Vaga>().Where(x => x.Id == marcacao.VagaId));
        var agenda = MarcacaoService.Obter(repo.Consultar<Agenda>().Where(x => x.Id == vaga.AgendaId));
        if (agenda.Unidade != sessao.Territorio) throw new UnauthorizedAccessException();
        var registro = repo.Consultar<Atendimento>().SingleOrDefault(x => x.AgendamentoId == id)
            ?? throw new RegraException("Não há falta registrada para esta marcação.");
        var agora = relogio.GetUtcNow();
        registro.CorrigirFaltaAutomatica(agora, parametros.PrazoCorrecaoFalta, motivo?.Trim() ?? "");
        var solicitacao = MarcacaoService.Obter(repo.Consultar<Solicitacao>().Where(x => x.Id == marcacao.SolicitacaoId));
        marcacao.Situacao = SituacaoMarcacao.Realizada;
        repo.Adicionar(solicitacao.CorrigirFaltaAutomatica(sessao.Login, agora, motivo!.Trim()));
        auditoria.Registrar(sessao.Login, "Corrigir falta automática", id, SituacaoMarcacao.Faltou.ToString(),
            SituacaoMarcacao.Realizada.ToString());
        await repo.Salvar(ct);
    }
}
