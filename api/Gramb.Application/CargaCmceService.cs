using Gramb.Domain;

namespace Gramb.Application;

public sealed class CargaCmceService(IRepositorio repo, ICmceGateway cmce, TimeProvider relogio)
{
    public async Task Carregar(CancellationToken ct)
    {
        var agora = relogio.GetUtcNow();
        var local = agora.ToOffset(TimeSpan.FromHours(-3));
        var competencia = new DateOnly(local.Year, local.Month, 1);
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

        repo.Adicionar(new Carga(Guid.NewGuid(), agora));
        await repo.Salvar(ct);
        await AtualizarIndicadores(ct);
    }

    public async Task AtualizarIndicadores(CancellationToken ct)
    {
        foreach (var grupo in repo.Consultar<Agenda>().ToArray().GroupBy(x => new { x.ItemId, x.Unidade, x.Geres }))
        {
            var ids = grupo.Select(x => x.Id).ToArray();
            var vagas = repo.Consultar<Vaga>().Where(x => ids.Contains(x.AgendaId));
            var existente = repo.Consultar<Indicador>().SingleOrDefault(x =>
                x.ItemId == grupo.Key.ItemId && x.Unidade == grupo.Key.Unidade && x.Geres == grupo.Key.Geres);
            var oferta = vagas.Count();
            var ocupacao = vagas.Count(x => x.Ocupada);
            var fila = repo.Consultar<EntradaFila>().Count(x => x.ItemId == grupo.Key.ItemId && x.Ativa);
            var faltas = (from a in repo.Consultar<Agendamento>()
                          join v in vagas on a.VagaId equals v.Id
                          where a.Situacao == SituacaoMarcacao.Faltou select a.Id).Count();
            if (existente is null)
                repo.Adicionar(new Indicador(Guid.NewGuid(), grupo.Key.ItemId, grupo.Key.Unidade, grupo.Key.Geres,
                    oferta, ocupacao, fila, faltas));
            else
                existente.Atualizar(oferta, ocupacao, fila, faltas);
        }
        await repo.Salvar(ct);
    }
}
