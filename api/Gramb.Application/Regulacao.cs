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
                              solicitacao.DadosClinicos, solicitacao.Motivo, solicitacao.Complemento)).ToArray();

        foreach (var dto in resultados) auditoria.Registrar(sessao.Login, "Consultar solicitação", dto.Id);
        await repo.Salvar(ct);
        return resultados;
    }

    /// <summary>UC23 passos 1 e 2: busca o paciente pelo CNS ou CPF fictício no município do operador (acesso registrado, RNF14).</summary>
    public async Task<PacienteDto?> BuscarPaciente(Sessao sessao, string? documento, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.OperadorSms);
        var numero = Documentos.Normalizar(documento) ?? throw new RegraException("Informe o CNS ou o CPF.");
        var paciente = repo.Consultar<Paciente>().FirstOrDefault(x => (x.Cns == numero || x.Cpf == numero) && x.Municipio == sessao.Territorio);
        auditoria.Registrar(sessao.Login, "Buscar paciente", paciente?.Id ?? Guid.Empty, null, paciente is null ? "não encontrado" : "encontrado");
        await repo.Salvar(ct);
        return paciente is null ? null : new(paciente.Id, paciente.Codigo, paciente.Nome, paciente.Cns, paciente.Cpf);
    }

    /// <summary>UC23 A1: paciente não encontrado; o operador cadastra com os dados mínimos (só fictícios).</summary>
    public async Task<PacienteDto> CadastrarPaciente(Sessao sessao, PacienteCmd cmd, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.OperadorSms);
        var municipio = sessao.Territorio ?? throw new UnauthorizedAccessException();
        if (string.IsNullOrWhiteSpace(cmd.Nome) || cmd.Nome.Trim().Length > 120) throw new RegraException("Informe o nome (até 120 caracteres).");
        var sequencia = repo.Consultar<Paciente>().Count() + 1;
        var paciente = new Paciente(Guid.NewGuid(), $"FIC-{sequencia:0000}", cmd.Nome.Trim(), municipio);
        paciente.DefinirDocumentos(cmd.Cns, cmd.Cpf);
        if (paciente.Cns is { } cns && repo.Consultar<Paciente>().Any(x => x.Cns == cns))
            throw new RegraException("Já existe paciente com esse CNS.");
        if (paciente.Cpf is { } cpf && repo.Consultar<Paciente>().Any(x => x.Cpf == cpf))
            throw new RegraException("Já existe paciente com esse CPF.");
        repo.Adicionar(paciente);
        auditoria.Registrar(sessao.Login, "Cadastrar paciente", paciente.Id, null, paciente.Codigo);
        await repo.Salvar(ct);
        return new(paciente.Id, paciente.Codigo, paciente.Nome, paciente.Cns, paciente.Cpf);
    }

    public async Task Ajustar(Sessao sessao, Guid id, string? justificativa, string? dadosClinicos, string? cancelar, CancellationToken ct,
        string? complemento = null, int? prioridade = null)
    {
        escopo.Exigir(sessao, Perfil.OperadorSms);
        if (prioridade is < 1 or > 3) throw new RegraException("Selecione uma prioridade de 1 a 3.");
        var solicitacao = repo.Consultar<Solicitacao>().SingleOrDefault(x => x.Id == id && x.Municipio == sessao.Territorio)
            ?? throw new RegraException("Solicitação indisponível no seu município.");
        var anterior = solicitacao.Estado.ToString();
        var agora = relogio.GetUtcNow();
        var evento = cancelar is not null
            ? solicitacao.Transitar(Estado.Cancelada, sessao.Login, agora, cancelar.Trim())
            : solicitacao.Reenviar(justificativa?.Trim() ?? "", dadosClinicos?.Trim() ?? "", sessao.Login, agora, complemento, prioridade);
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

public sealed record PendenteDto(Guid Id, string Paciente, string Item, Guid ItemId, int Prioridade, string Justificativa,
    string DadosClinicos, DateTimeOffset? EnviadaEm, string? Complemento = null);
public sealed record PacienteDto(Guid Id, string Codigo, string Nome, string? Cns, string? Cpf);
public sealed record PacienteCmd(string? Nome, string? Cns, string? Cpf);
public sealed record EventoDto(string Estado, string Autor, DateTimeOffset Instante, string? Motivo);
public sealed record SolicitacaoAnteriorDto(string Item, string Estado, string? Motivo, DateTimeOffset? Inicio);
public sealed record HistoricoPacienteDto(EventoDto[] Eventos, SolicitacaoAnteriorDto[] Anteriores);

public sealed class AvaliacaoService(IRepositorio repo, EscopoPolicy escopo, FilaService fila,
    AuditoriaService auditoria, NotificacaoService notificacoes, TimeProvider relogio)
{
    /// <summary>UC25: pendentes ordenadas por prioridade clínica e tempo de espera (RF36), com filtros por item e prioridade.</summary>
    public async Task<PendenteDto[]> Pendentes(Sessao sessao, Guid? item, int? prioridade, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.MedicoRegulador);
        var consulta = repo.Consultar<Solicitacao>().Where(x => x.Estado == Estado.AguardandoAvaliacao);
        if (item is { } id) consulta = consulta.Where(x => x.ItemId == id);
        if (prioridade is { } p) consulta = consulta.Where(x => x.Prioridade == p);
        var linhas = (from solicitacao in consulta
                      join paciente in repo.Consultar<Paciente>() on solicitacao.PacienteId equals paciente.Id
                      join i in repo.Consultar<ItemAgendamento>() on solicitacao.ItemId equals i.Id
                      select new PendenteDto(solicitacao.Id, paciente.Nome, i.Nome, i.Id, solicitacao.Prioridade,
                          solicitacao.Justificativa, solicitacao.DadosClinicos,
                          repo.Consultar<HistoricoEstado>().Where(h => h.SolicitacaoId == solicitacao.Id &&
                              h.Estado == Estado.AguardandoAvaliacao).Max(h => (DateTimeOffset?)h.Instante), solicitacao.Complemento))
            .ToArray().OrderByDescending(x => x.Prioridade).ThenBy(x => x.EnviadaEm).ToArray();
        foreach (var linha in linhas) auditoria.Registrar(sessao.Login, "Consultar solicitação", linha.Id);
        await repo.Salvar(ct);
        return linhas;
    }

    /// <summary>UC25 A1: o médico consulta o histórico do paciente antes de decidir (acesso registrado, RNF14).</summary>
    public async Task<HistoricoPacienteDto> HistoricoPaciente(Sessao sessao, Guid id, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.MedicoRegulador);
        var solicitacao = repo.Consultar<Solicitacao>().SingleOrDefault(x => x.Id == id)
            ?? throw new RegraException("Solicitação não encontrada.");
        var eventos = repo.Consultar<HistoricoEstado>().Where(x => x.SolicitacaoId == id).OrderBy(x => x.Instante)
            .Select(x => new EventoDto(x.Estado.ToString(), x.Autor, x.Instante, x.Motivo)).ToArray();
        var anteriores = (from s in repo.Consultar<Solicitacao>()
                          join i in repo.Consultar<ItemAgendamento>() on s.ItemId equals i.Id
                          where s.PacienteId == solicitacao.PacienteId && s.Id != id
                          select new SolicitacaoAnteriorDto(i.Nome, s.Estado.ToString(), s.Motivo,
                              repo.Consultar<HistoricoEstado>().Where(h => h.SolicitacaoId == s.Id).Min(h => (DateTimeOffset?)h.Instante)))
            .ToArray().OrderByDescending(x => x.Inicio).ToArray();
        auditoria.Registrar(sessao.Login, "Consultar histórico do paciente", solicitacao.PacienteId);
        await repo.Salvar(ct);
        return new(eventos, anteriores);
    }

    public async Task Decidir(Sessao sessao, Guid id, DecisaoCmd cmd, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.MedicoRegulador);
        if (cmd.Destino is not (Estado.Autorizada or Estado.Rejeitada or Estado.Retornada))
            throw new RegraException("Decisão inválida.");
        var solicitacao = repo.Consultar<Solicitacao>().SingleOrDefault(x => x.Id == id)
            ?? throw new RegraException("Solicitação não encontrada.");
        // UC25 E1: já decidida por outro regulador (o token de concorrência em Estado cobre a decisão simultânea).
        if (solicitacao.Estado != Estado.AguardandoAvaliacao)
            throw new RegraException("Esta solicitação já foi decidida por outro regulador. A lista foi recarregada.");
        var agora = relogio.GetUtcNow();
        var anterior = solicitacao.Estado.ToString();
        if (cmd.Destino == Estado.Autorizada && cmd.Prioridade is { } prioridade) solicitacao.DefinirPrioridade(prioridade); // UC26 passo 1
        // Na autorização, o motivo é a observação opcional ao agendador (UC26 A1), guardada no histórico.
        repo.Adicionar(solicitacao.Transitar(cmd.Destino, sessao.Login, agora, string.IsNullOrWhiteSpace(cmd.Motivo) ? null : cmd.Motivo.Trim()));
        if (cmd.Destino == Estado.Autorizada) fila.Inserir(solicitacao, agora);
        // UC26–UC28 passo 4: a secretaria solicitante é avisada da decisão.
        var protocolo = solicitacao.Id.ToString()[..8];
        notificacoes.Notificar(Perfil.OperadorSms, solicitacao.Municipio, cmd.Destino switch
        {
            Estado.Autorizada => "Solicitação autorizada",
            Estado.Rejeitada => "Solicitação rejeitada",
            _ => "Solicitação retornada"
        }, cmd.Destino switch
        {
            Estado.Autorizada => $"Protocolo {protocolo} autorizado com prioridade {solicitacao.Prioridade} e incluído na fila." +
                (solicitacao.Motivo is { } obs ? $" Observação ao agendador: {obs}" : ""),
            Estado.Rejeitada => $"Protocolo {protocolo} rejeitado: {solicitacao.Motivo}",
            _ => $"Protocolo {protocolo} retornado para ajuste: {solicitacao.Motivo} (UC24)."
        });
        auditoria.Registrar(sessao.Login, "Decidir solicitação", id, anterior, solicitacao.Estado.ToString());
        await repo.Salvar(ct);
    }
}

public sealed record FiltroFila(Guid? Item = null, int? Prioridade = null, string? Municipio = null, int Pagina = 1, int Tamanho = 50);
public sealed record EntradaFilaDto(Guid SolicitacaoId, string Protocolo, Guid ItemId, string Item, string Municipio,
    int Prioridade, DateTimeOffset AutorizadaEm, int Posicao, int EsperaDias);
public sealed record FilaDto(int Total, int Pagina, int Tamanho, string[] Municipios, EntradaFilaDto[] Entradas);
public sealed record ResumoFilaDto(string Item, string Municipio, int Total, decimal TempoMedioDias, int Prioridade3,
    int Prioridade2, int Prioridade1);

public sealed class FilaService(IRepositorio repo, EscopoPolicy escopo, TimeProvider relogio)
{
    public const int TamanhoMaximo = 200;

    public IOrderedQueryable<EntradaFila> Ordenar(IQueryable<EntradaFila> consulta) =>
        consulta.OrderByDescending(x => x.Prioridade).ThenBy(x => x.AutorizadaEm).ThenBy(x => x.Ordem);

    /// <summary>UC29: fila ordenada pela RN08 no escopo do perfil (RF16), com filtros, posição, espera e paginação (RNF15).</summary>
    public FilaDto Listar(Sessao sessao, FiltroFila filtro)
    {
        escopo.Exigir(sessao, Perfil.OperadorSms, Perfil.MedicoRegulador, Perfil.OperadorCentral);
        if (filtro.Pagina < 1 || filtro.Tamanho < 1 || filtro.Tamanho > TamanhoMaximo)
            throw new RegraException($"Página deve ser 1 ou mais e o tamanho entre 1 e {TamanhoMaximo}.");
        var consulta = repo.Consultar<EntradaFila>().Where(x => x.Ativa);
        if (sessao.Perfil == Perfil.OperadorSms) consulta = consulta.Where(x => x.Municipio == sessao.Territorio);
        var municipios = consulta.Select(x => x.Municipio).Distinct().OrderBy(x => x).ToArray();
        if (filtro.Item is { } id) consulta = consulta.Where(x => x.ItemId == id);
        if (!string.IsNullOrWhiteSpace(filtro.Municipio)) consulta = consulta.Where(x => x.Municipio == filtro.Municipio);
        var ordenadas = Ordenar(consulta).ToArray();
        // A posição é contada dentro da fila de cada item e município, como na marcação (UC31), antes do filtro de prioridade.
        var posicoes = ordenadas.GroupBy(x => new { x.ItemId, x.Municipio })
            .SelectMany(g => g.Select((x, i) => (x.Id, Posicao: i + 1))).ToDictionary(x => x.Id, x => x.Posicao);
        if (filtro.Prioridade is { } prioridade) ordenadas = ordenadas.Where(x => x.Prioridade == prioridade).ToArray();
        var nomes = repo.Consultar<ItemAgendamento>().ToDictionary(x => x.Id, x => x.Nome);
        var agora = relogio.GetUtcNow();
        var pagina = ordenadas.Skip((filtro.Pagina - 1) * filtro.Tamanho).Take(filtro.Tamanho)
            .Select(x => new EntradaFilaDto(x.SolicitacaoId, x.SolicitacaoId.ToString()[..8], x.ItemId,
                nomes.GetValueOrDefault(x.ItemId, "—"), x.Municipio, x.Prioridade, x.AutorizadaEm, posicoes[x.Id],
                (int)(agora - x.AutorizadaEm).TotalDays)).ToArray();
        return new(ordenadas.Length, filtro.Pagina, filtro.Tamanho, municipios, pagina);
    }

    /// <summary>UC29 A1 e D10: o gestor vê só totais e tempo médio de espera, sem dado pessoal nem protocolo.</summary>
    public ResumoFilaDto[] Resumo(Sessao sessao, Guid? item)
    {
        escopo.Exigir(sessao, Perfil.GestorGramb, Perfil.GestorGeres);
        var consulta = repo.Consultar<EntradaFila>().Where(x => x.Ativa);
        if (sessao.Perfil == Perfil.GestorGeres)
        {
            // Sem entidade Municipio (V01): os municípios da Geres são os que recebem cota dela.
            var municipios = repo.Consultar<Cota>().Where(x => x.Geres == sessao.Territorio && x.Municipio != null)
                .Select(x => x.Municipio!).Distinct().ToArray();
            consulta = consulta.Where(x => municipios.Contains(x.Municipio));
        }
        if (item is { } id) consulta = consulta.Where(x => x.ItemId == id);
        var nomes = repo.Consultar<ItemAgendamento>().ToDictionary(x => x.Id, x => x.Nome);
        var agora = relogio.GetUtcNow();
        return consulta.ToArray().GroupBy(x => new { x.ItemId, x.Municipio })
            .Select(g => new ResumoFilaDto(nomes.GetValueOrDefault(g.Key.ItemId, "—"), g.Key.Municipio, g.Count(),
                Math.Round((decimal)g.Average(x => (agora - x.AutorizadaEm).TotalDays), 1),
                g.Count(x => x.Prioridade == 3), g.Count(x => x.Prioridade == 2), g.Count(x => x.Prioridade == 1)))
            .OrderBy(x => x.Item).ThenBy(x => x.Municipio).ToArray();
    }

    public void Inserir(Solicitacao solicitacao, DateTimeOffset agora) =>
        repo.Adicionar(new EntradaFila(Guid.NewGuid(), solicitacao.Id, solicitacao.ItemId, solicitacao.Municipio,
            solicitacao.Prioridade, agora, 0));

    public void Alterar(EntradaFila entrada, bool ativa) => entrada.Ativa = ativa;
}
