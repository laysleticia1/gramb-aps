using Gramb.Domain;

namespace Gramb.Application;

public sealed class ComprovanteService(IRepositorio repo, EscopoPolicy escopo, AuditoriaService auditoria)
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
                          vaga.Horario, marcacao.Situacao)).ToArray();
        foreach (var linha in linhas) auditoria.Registrar(sessao.Login, "Consultar marcação", linha.Id);
        await repo.Salvar(ct);
        return linhas;
    }
}

public sealed class MarcacaoService(IRepositorio repo, EscopoPolicy escopo, FilaService fila,
    ComprovanteService comprovante, AuditoriaService auditoria, TimeProvider relogio)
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
        if (marcacao.Situacao != SituacaoMarcacao.Ativa) throw new RegraException("A marcação não está ativa.");
        var vaga = Obter<Vaga>(repo.Consultar<Vaga>().Where(x => x.Id == marcacao.VagaId));
        var cota = Obter<Cota>(repo.Consultar<Cota>().Where(x => x.Id == marcacao.CotaId));
        var entrada = Obter<EntradaFila>(repo.Consultar<EntradaFila>().Where(x => x.SolicitacaoId == solicitacao.Id));
        var agora = relogio.GetUtcNow();

        vaga.Liberar();
        cota.Restituir();
        fila.Alterar(entrada, true);
        marcacao.Situacao = SituacaoMarcacao.Desmarcada;
        repo.Adicionar(solicitacao.Transitar(Estado.Autorizada, sessao.Login, agora, motivo.Trim()));
        repo.Adicionar(new OutboxSync(Guid.NewGuid(), id, "desmarcar", agora));
        auditoria.Registrar(sessao.Login, "Desmarcar", id, SituacaoMarcacao.Ativa.ToString());
        await repo.Salvar(ct);
    }

    internal static T Obter<T>(IQueryable<T> consulta) where T : class =>
        consulta.SingleOrDefault() ?? throw new RegraException("Registro indisponível.");
}

public sealed class AtendimentoService(IRepositorio repo, EscopoPolicy escopo, AuditoriaService auditoria, TimeProvider relogio)
{
    public async Task Registrar(Sessao sessao, Guid id, bool compareceu, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.OperadorUe);
        var marcacao = MarcacaoService.Obter(repo.Consultar<Agendamento>().Where(x => x.Id == id));
        var vaga = MarcacaoService.Obter(repo.Consultar<Vaga>().Where(x => x.Id == marcacao.VagaId));
        var agenda = MarcacaoService.Obter(repo.Consultar<Agenda>().Where(x => x.Id == vaga.AgendaId));
        if (agenda.Unidade != sessao.Territorio) throw new UnauthorizedAccessException();
        if (marcacao.Situacao != SituacaoMarcacao.Ativa) throw new RegraException("A marcação não está ativa.");
        var agora = relogio.GetUtcNow();
        if (vaga.Horario > agora) throw new RegraException("O horário marcado ainda não chegou.");
        var solicitacao = MarcacaoService.Obter(repo.Consultar<Solicitacao>().Where(x => x.Id == marcacao.SolicitacaoId));
        marcacao.Situacao = compareceu ? SituacaoMarcacao.Realizada : SituacaoMarcacao.Faltou;
        repo.Adicionar(new Atendimento(Guid.NewGuid(), id, compareceu, agora));
        repo.Adicionar(solicitacao.Transitar(compareceu ? Estado.Realizada : Estado.Faltou, sessao.Login, agora));
        auditoria.Registrar(sessao.Login, "Registrar atendimento", id, SituacaoMarcacao.Ativa.ToString());
        await repo.Salvar(ct);
    }
}
