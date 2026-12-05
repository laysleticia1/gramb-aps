using Gramb.Domain;

namespace Gramb.Application;

public sealed class SolicitacaoService(IRepositorio repo, EscopoPolicy escopo, AuditoriaService auditoria, TimeProvider relogio)
{
    public object Catalogo(Sessao sessao) => new
    {
        Itens = repo.Consultar<ItemAgendamento>().OrderBy(x => x.Nome).ToArray(),
        Pacientes = sessao.Perfil == Perfil.OperadorSms
            ? repo.Consultar<Paciente>().Where(x => x.Municipio == sessao.Territorio).ToArray()
            : []
    };

    public async Task<SolicitacaoDto[]> Listar(Sessao sessao, bool avaliacao, CancellationToken ct)
    {
        escopo.Exigir(sessao, avaliacao ? Perfil.MedicoRegulador : Perfil.OperadorSms);
        var consulta = avaliacao
            ? repo.Consultar<Solicitacao>().Where(x => x.Estado == Estado.AguardandoAvaliacao)
            : repo.Consultar<Solicitacao>().Where(x => x.Municipio == sessao.Territorio);

        var resultados = (from solicitacao in consulta
                          join paciente in repo.Consultar<Paciente>() on solicitacao.PacienteId equals paciente.Id
                          join item in repo.Consultar<ItemAgendamento>() on solicitacao.ItemId equals item.Id
                          select new SolicitacaoDto(solicitacao.Id, paciente.Nome, item.Nome, item.Id,
                              solicitacao.Prioridade, solicitacao.Estado, solicitacao.Justificativa,
                              solicitacao.DadosClinicos, solicitacao.Motivo)).ToArray();

        foreach (var dto in resultados) auditoria.Registrar(sessao.Login, "Consultar solicitação", dto.Id);
        await repo.Salvar(ct);
        return resultados;
    }

    public async Task Ajustar(Sessao sessao, Guid id, string? justificativa, string? dadosClinicos, string? cancelar, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.OperadorSms);
        var solicitacao = repo.Consultar<Solicitacao>().SingleOrDefault(x => x.Id == id && x.Municipio == sessao.Territorio)
            ?? throw new RegraException("Solicitação indisponível no seu município.");
        var anterior = solicitacao.Estado.ToString();
        var agora = relogio.GetUtcNow();
        var evento = cancelar is not null
            ? solicitacao.Transitar(Estado.Cancelada, sessao.Login, agora, cancelar.Trim())
            : solicitacao.Reenviar(justificativa?.Trim() ?? "", dadosClinicos?.Trim() ?? "", sessao.Login, agora);
        repo.Adicionar(evento);
        auditoria.Registrar(sessao.Login, "Ajustar solicitação", id, anterior);
        await repo.Salvar(ct);
    }

    public async Task<Guid> Criar(Sessao sessao, SolicitacaoCmd cmd, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.OperadorSms);
        var municipio = sessao.Territorio ?? throw new UnauthorizedAccessException();
        if (!repo.Consultar<Paciente>().Any(x => x.Id == cmd.PacienteId && x.Municipio == municipio))
            throw new RegraException("Selecione um paciente fictício do seu município.");
        if (!repo.Consultar<ItemAgendamento>().Any(x => x.Id == cmd.ItemId))
            throw new RegraException("Item de agendamento inválido.");

        if (!cmd.ConfirmarDuplicidade && repo.Consultar<Solicitacao>().Any(x =>
            x.PacienteId == cmd.PacienteId && x.ItemId == cmd.ItemId &&
            x.Estado != Estado.Rejeitada && x.Estado != Estado.Cancelada &&
            x.Estado != Estado.Realizada && x.Estado != Estado.Faltou))
            throw new RegraException("Há solicitação em aberto para o paciente e item. Confirme a duplicidade para prosseguir.");

        var solicitacao = new Solicitacao(Guid.NewGuid(), cmd.PacienteId, cmd.ItemId, municipio,
            cmd.Prioridade, cmd.Justificativa.Trim(), cmd.DadosClinicos.Trim());
        repo.Adicionar(solicitacao);
        var agora = relogio.GetUtcNow();
        repo.Adicionar(new HistoricoEstado(Guid.NewGuid(), solicitacao.Id, Estado.Rascunho, sessao.Login, agora, null));
        if (!cmd.Rascunho)
            repo.Adicionar(solicitacao.Transitar(Estado.AguardandoAvaliacao, sessao.Login, agora));
        auditoria.Registrar(sessao.Login, "Criar solicitação", solicitacao.Id);
        await repo.Salvar(ct);
        return solicitacao.Id;
    }
}

public sealed class AvaliacaoService(IRepositorio repo, EscopoPolicy escopo, FilaService fila,
    AuditoriaService auditoria, TimeProvider relogio)
{
    public async Task Decidir(Sessao sessao, Guid id, DecisaoCmd cmd, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.MedicoRegulador);
        if (cmd.Destino is not (Estado.Autorizada or Estado.Rejeitada or Estado.Retornada))
            throw new RegraException("Decisão inválida.");
        var solicitacao = repo.Consultar<Solicitacao>().SingleOrDefault(x => x.Id == id)
            ?? throw new RegraException("Solicitação não encontrada.");
        var agora = relogio.GetUtcNow();
        var anterior = solicitacao.Estado.ToString();
        repo.Adicionar(solicitacao.Transitar(cmd.Destino, sessao.Login, agora, cmd.Motivo?.Trim()));
        if (cmd.Destino == Estado.Autorizada) fila.Inserir(solicitacao, agora);
        auditoria.Registrar(sessao.Login, "Decidir solicitação", id, anterior);
        await repo.Salvar(ct);
    }
}

public sealed class FilaService(IRepositorio repo, EscopoPolicy escopo)
{
    public IOrderedQueryable<EntradaFila> Ordenar(IQueryable<EntradaFila> consulta) =>
        consulta.OrderByDescending(x => x.Prioridade).ThenBy(x => x.AutorizadaEm).ThenBy(x => x.Ordem);

    public EntradaFila[] Listar(Sessao sessao, Guid? item)
    {
        escopo.Exigir(sessao, Perfil.OperadorSms, Perfil.MedicoRegulador, Perfil.OperadorCentral);
        var consulta = repo.Consultar<EntradaFila>().Where(x => x.Ativa);
        if (sessao.Perfil == Perfil.OperadorSms) consulta = consulta.Where(x => x.Municipio == sessao.Territorio);
        if (item is { } id) consulta = consulta.Where(x => x.ItemId == id);
        return Ordenar(consulta).ToArray();
    }

    public void Inserir(Solicitacao solicitacao, DateTimeOffset agora) =>
        repo.Adicionar(new EntradaFila(Guid.NewGuid(), solicitacao.Id, solicitacao.ItemId, solicitacao.Municipio,
            solicitacao.Prioridade, agora, 0));

    public void Alterar(EntradaFila entrada, bool ativa) => entrada.Ativa = ativa;
}
