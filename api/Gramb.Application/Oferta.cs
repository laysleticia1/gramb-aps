using Gramb.Domain;

namespace Gramb.Application;

public sealed class AgendaService(IRepositorio repo, TimeProvider relogio)
{
    public object Listar(bool apenasLivres)
    {
        var agora = relogio.GetUtcNow();
        return
        (from vaga in repo.Consultar<Vaga>()
         join agenda in repo.Consultar<Agenda>() on vaga.AgendaId equals agenda.Id
         join item in repo.Consultar<ItemAgendamento>() on agenda.ItemId equals item.Id
         where !apenasLivres || (!vaga.Ocupada && vaga.Horario > agora)
         orderby vaga.Horario
         select new { vaga.Id, vaga.Horario, vaga.Ocupada, agenda.ItemId, Item = item.Nome, agenda.Unidade }).ToArray();
    }
}

public sealed record FiltroCota(Guid? Item = null, DateOnly? Competencia = null, string? Territorio = null);
public sealed record CotaDto(string Item, Guid ItemId, string Geres, string? Municipio, DateOnly Competencia,
    int Quantidade, int Usadas, int Saldo);
public sealed record CotasDto(DateTimeOffset? UltimaSincronizacao, bool Desatualizada, DateOnly[] Competencias,
    string[] Territorios, CotaDto[] Cotas);

/// <summary>UC21: cota, uso e saldo no escopo do perfil (RF32, RF16), com filtros de item, período e território.</summary>
public sealed class CotaService(IRepositorio repo, EscopoPolicy escopo, PainelService painel)
{
    public CotasDto Listar(Sessao sessao, FiltroCota filtro)
    {
        var consulta = escopo.Cotas(sessao, repo.Consultar<Cota>());
        var competencias = consulta.Select(x => x.Competencia).Distinct().OrderByDescending(x => x).ToArray();
        var territorios = consulta.Select(x => x.Municipio ?? x.Geres).Distinct().OrderBy(x => x).ToArray();
        if (filtro.Item is { } item) consulta = consulta.Where(x => x.ItemId == item);
        if (filtro.Competencia is { } competencia) consulta = consulta.Where(x => x.Competencia == competencia);
        if (!string.IsNullOrWhiteSpace(filtro.Territorio))
            consulta = consulta.Where(x => x.Municipio == filtro.Territorio || (x.Municipio == null && x.Geres == filtro.Territorio));
        var cotas = (from cota in consulta
                     join i in repo.Consultar<ItemAgendamento>() on cota.ItemId equals i.Id
                     orderby cota.Competencia descending, i.Nome
                     select new CotaDto(i.Nome, i.Id, cota.Geres, cota.Municipio, cota.Competencia,
                         cota.Quantidade, cota.Usadas, cota.Quantidade - cota.Usadas)).ToArray();
        var ultima = painel.UltimaCarga();
        return new(ultima, painel.Desatualizado(ultima), competencias, territorios, cotas);
    }
}
