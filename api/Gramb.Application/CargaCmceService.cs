using Gramb.Domain;

namespace Gramb.Application;

/// <summary>UC09 e AD09: a carga grava os indicadores por competência; o painel só lê a tabela Indicador.</summary>
public sealed class CargaCmceService(IRepositorio repo, ICmceGateway cmce, ParametroService parametros, TimeProvider relogio)
{
    public async Task Carregar(CancellationToken ct)
    {
        var agora = relogio.GetUtcNow();
        var local = TimeZoneInfo.ConvertTime(agora, parametros.Fuso);
        var competencia = parametros.Competencia(agora);
        var agendas = repo.Consultar<Agenda>().ToList();

        foreach (var item in cmce.LerItens())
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

        await repo.Salvar(ct);
        ImportarMovimentos(competencia);
        repo.Adicionar(new Carga(Guid.NewGuid(), agora));
        await repo.Salvar(ct);
        await AtualizarIndicadores(ct);
    }

    /// <summary>Movimento agregado do CMCE: meses anteriores e unidades que não operam no GRAMB.</summary>
    private void ImportarMovimentos(DateOnly competencia)
    {
        var existentes = repo.Consultar<Indicador>().ToList();
        foreach (var m in cmce.LerMovimentos(competencia, parametros.Valores.MesesHistorico))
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

        foreach (var grupo in repo.Consultar<Agenda>().Where(x => x.Competencia == competencia).ToArray()
                     .GroupBy(x => new { x.ItemId, x.Unidade, x.Geres }))
        {
            var ids = grupo.Select(x => x.Id).ToArray();
            var vagas = repo.Consultar<Vaga>().Where(x => ids.Contains(x.AgendaId));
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
