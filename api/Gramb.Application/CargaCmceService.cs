using Gramb.Domain;

namespace Gramb.Application;

/// <summary>UC09 e AD09: a carga grava os indicadores por competência; o painel só lê a tabela Indicador.</summary>
public sealed class CargaCmceService(IRepositorio repo, ICmceGateway cmce, ParametroService parametros, TimeProvider relogio)
{
    /// <summary>
    /// UC09: lê o CMCE, valida estrutura e registros (passo 3), grava o válido (passo 4), registra resultado, data e
    /// volume (passo 5, RF23) e recalcula os indicadores (passo 6). Falha do CMCE ou de estrutura não publica nada (E1, E2).
    /// </summary>
    public async Task<Carga> Carregar(CancellationToken ct, string autor = "Temporizador", bool manual = false)
    {
        var agora = relogio.GetUtcNow();
        var competencia = parametros.Competencia(agora);
        var carga = Carga.Iniciar(agora, autor, manual);
        IReadOnlyList<ItemAgendamento> itens;
        LoteCmce lote;
        try
        {
            itens = cmce.LerItens();
            lote = cmce.LerMovimentos(competencia, parametros.Valores.MesesHistorico);
        }
        catch (HttpRequestException ex)
        {
            carga.Falhar(relogio.GetUtcNow(), "CMCE indisponível: " + ex.Message);
            repo.Adicionar(carga);
            await repo.Salvar(ct);
            return carga;
        }

        // P-C09: falha de estrutura rejeita a carga inteira.
        if (lote.Versao != LoteCmce.VersaoSuportada || lote.Movimentos is null)
        {
            carga.Falhar(relogio.GetUtcNow(), $"Estrutura do lote inválida (versão {lote.Versao ?? "ausente"}); nada foi publicado.");
            repo.Adicionar(carga);
            await repo.Salvar(ct);
            return carga;
        }

        // P-C09: registros inválidos são isolados e listados; o restante válido é aceito.
        var catalogo = itens.Select(x => x.Id).ToHashSet();
        var validos = new List<MovimentoCmce>();
        var rejeitados = 0;
        foreach (var (movimento, indice) in lote.Movimentos.Select((m, i) => (m, i + 1)))
        {
            var problema = Validar(movimento, catalogo, competencia);
            if (problema is null) { validos.Add(movimento); continue; }
            rejeitados++;
            repo.Adicionar(new Inconsistencia(Guid.NewGuid(), carga.Id,
                $"Registro {indice} · {movimento.Unidade} · {movimento.Competencia:MM/yyyy}", problema.Value.Campo, problema.Value.Descricao));
        }

        CriarAgendasDoMes(itens, agora, competencia);
        ImportarMovimentos(validos, competencia);
        carga.Concluir(relogio.GetUtcNow(), validos.Count, rejeitados);
        repo.Adicionar(carga);
        await repo.Salvar(ct); // E3: se falhar aqui, a carga não fica registrada como concluída.
        await AtualizarIndicadores(ct);
        return carga;
    }

    /// <summary>UC09 passo 3: campos obrigatórios e consistência de cada registro agregado.</summary>
    public static (string Campo, string Descricao)? Validar(MovimentoCmce m, ISet<Guid> catalogo, DateOnly competenciaAtual)
    {
        if (!catalogo.Contains(m.ItemId)) return ("ItemId", "Item de agendamento fora do catálogo do CMCE.");
        if (string.IsNullOrWhiteSpace(m.Unidade)) return ("Unidade", "Unidade executante não informada.");
        if (string.IsNullOrWhiteSpace(m.Geres)) return ("Geres", "Geres não informada.");
        if (m.Competencia > competenciaAtual || m.Competencia.Day != 1) return ("Competencia", "Competência futura ou inválida.");
        if (new[] { m.ListaTotal, m.Oferta, m.Ocupacao, m.Demanda, m.Fila, m.Faltas, m.Realizados, m.Entradas, m.Saidas }.Any(x => x < 0))
            return ("Valores", "Valor negativo em contagem.");
        if (m.Ocupacao > m.Oferta) return ("Ocupacao", "Ocupação maior que a oferta.");
        if (m.Faltas + m.Realizados > m.Ocupacao) return ("Faltas", "Faltas e atendimentos acima dos agendados.");
        return null;
    }

    private void CriarAgendasDoMes(IReadOnlyList<ItemAgendamento> itens, DateTimeOffset agora, DateOnly competencia)
    {
        var local = TimeZoneInfo.ConvertTime(agora, parametros.Fuso);
        var agendas = repo.Consultar<Agenda>().ToList();
        foreach (var item in itens)
        {
            if (!repo.Consultar<ItemAgendamento>().Any(x => x.Id == item.Id)) repo.Adicionar(item);
            if (agendas.Any(x => x.ItemId == item.Id && x.Competencia == competencia)) continue;
            var agenda = new Agenda(Guid.NewGuid(), item.Id, competencia, ReferenciaDemo.Unidade, ReferenciaDemo.Geres);
            repo.Adicionar(agenda);
            var horarios = Enumerable.Range(1, 8).Select(i => local.AddMinutes(i * 15))
                .Concat(Enumerable.Range(local.Day + 1, DateTime.DaysInMonth(local.Year, local.Month) - local.Day)
                    .Select(dia => new DateTimeOffset(local.Year, local.Month, dia, 14, 0, 0, local.Offset)))
                .Where(horario => horario.Month == local.Month).ToArray();
            foreach (var horario in horarios)
                repo.Adicionar(new Vaga(Guid.NewGuid(), agenda.Id, horario.ToUniversalTime()));

            var quantidade = horarios.Length;
            repo.Adicionar(new Cota(Guid.NewGuid(), item.Id, agenda.Geres, null, competencia, quantidade));
            repo.Adicionar(new Cota(Guid.NewGuid(), item.Id, agenda.Geres, ReferenciaDemo.Municipio, competencia, quantidade));
        }
    }

    /// <summary>Movimento agregado do CMCE: meses anteriores e unidades que não operam no GRAMB.</summary>
    private void ImportarMovimentos(IEnumerable<MovimentoCmce> movimentos, DateOnly competencia)
    {
        var existentes = repo.Consultar<Indicador>().ToList();
        foreach (var m in movimentos)
        {
            if (m.Competencia == competencia && m.Unidade == ReferenciaDemo.Unidade) continue;
            var indicador = Obter(existentes, m.ItemId, m.Unidade, m.Geres, m.Competencia);
            indicador.Atualizar(m.ListaTotal, m.Oferta, m.Ocupacao, m.Demanda, m.Fila, m.Faltas, m.Realizados, m.Entradas, m.Saidas);
        }
    }

    /// <summary>Recalcula o mês atual com os dados operacionais do GRAMB e reclassifica todos (RN01–RN03).</summary>
    public async Task AtualizarIndicadores(CancellationToken ct)
    {
        var competencia = parametros.Competencia(relogio.GetUtcNow());
        var existentes = repo.Consultar<Indicador>().ToList();
        var solicitacoes = repo.Consultar<Solicitacao>().Select(x => new { x.Id, x.ItemId, x.Estado }).ToArray();
        var historico = repo.Consultar<HistoricoEstado>()
            .Where(x => x.Estado == Estado.AguardandoAvaliacao || x.Estado == Estado.Marcada)
            .Select(x => new { x.SolicitacaoId, x.Estado, x.Instante }).ToArray();
        var fila = repo.Consultar<EntradaFila>().Select(x => new { x.ItemId, x.Ativa, x.AutorizadaEm }).ToArray();
        bool NoMes(DateTimeOffset instante) => parametros.Competencia(instante) == competencia;
        Guid? ItemDe(Guid solicitacaoId) => solicitacoes.FirstOrDefault(x => x.Id == solicitacaoId)?.ItemId;

        foreach (var grupo in repo.Consultar<Agenda>().Where(x => x.Competencia == competencia && x.Status == StatusAgenda.Aceita).ToArray()
                     .GroupBy(x => new { x.ItemId, x.Unidade, x.Geres }))
        {
            var ids = grupo.Select(x => x.Id).ToArray();
            // Oferta = vagas disponíveis de agendas aceitas (UC17); propostas e canceladas não contam.
            var vagas = repo.Consultar<Vaga>().Where(x => ids.Contains(x.AgendaId) && x.Situacao == SituacaoVaga.Disponivel);
            var situacoes = (from a in repo.Consultar<Agendamento>()
                             join v in vagas on a.VagaId equals v.Id
                             select a.Situacao).ToArray();
            var item = grupo.Key.ItemId;
            var demanda = historico.Where(x => x.Estado == Estado.AguardandoAvaliacao)
                .GroupBy(x => x.SolicitacaoId).Where(g => NoMes(g.Min(x => x.Instante)) && ItemDe(g.Key) == item).Count();
            var saidas = historico.Count(x => x.Estado == Estado.Marcada && NoMes(x.Instante) && ItemDe(x.SolicitacaoId) == item);
            var listaTotal = solicitacoes.Count(x => x.ItemId == item &&
                x.Estado is Estado.AguardandoAvaliacao or Estado.Retornada or Estado.Autorizada);

            Obter(existentes, item, grupo.Key.Unidade, grupo.Key.Geres, competencia).Atualizar(
                listaTotal: listaTotal,
                oferta: vagas.Count(),
                ocupacao: vagas.Count(x => x.Ocupada),
                demanda: demanda,
                fila: fila.Count(x => x.ItemId == item && x.Ativa),
                faltas: situacoes.Count(x => x == SituacaoMarcacao.Faltou),
                realizados: situacoes.Count(x => x == SituacaoMarcacao.Realizada),
                entradas: fila.Count(x => x.ItemId == item && NoMes(x.AutorizadaEm)),
                saidas: saidas);
        }

        Reclassificar(existentes);
        await repo.Salvar(ct);
    }

    /// <summary>Aplica faixas (RN02) e limiares vigentes (RN03); usado também quando o UC06 altera os limiares.</summary>
    public void Reclassificar(IEnumerable<Indicador>? indicadores = null, Limiares? limiares = null)
    {
        var faixas = parametros.Faixas;
        limiares ??= parametros.Vigentes(repo);
        foreach (var indicador in indicadores ?? repo.Consultar<Indicador>().ToList())
            indicador.Classificar(faixas, limiares);
    }

    private Indicador Obter(List<Indicador> existentes, Guid item, string unidade, string geres, DateOnly competencia)
    {
        var indicador = existentes.FirstOrDefault(x => x.ItemId == item && x.Unidade == unidade && x.Geres == geres &&
            x.Competencia == competencia);
        if (indicador is not null) return indicador;
        indicador = new Indicador(Guid.NewGuid(), item, unidade, geres, competencia);
        repo.Adicionar(indicador);
        existentes.Add(indicador);
        return indicador;
    }
}
