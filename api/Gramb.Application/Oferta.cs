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

public sealed class CotaService(IRepositorio repo)
{
    public object Listar(Sessao sessao)
    {
        var consulta = repo.Consultar<Cota>();
        consulta = sessao.Perfil switch
        {
            Perfil.OperadorSms => consulta.Where(x => x.Municipio == sessao.Territorio),
            Perfil.GestorGeres => consulta.Where(x => x.Geres == sessao.Territorio),
            Perfil.GestorGramb or Perfil.Administrador or Perfil.OperadorCentral => consulta,
            _ => throw new UnauthorizedAccessException()
        };
        return (from cota in consulta
                join item in repo.Consultar<ItemAgendamento>() on cota.ItemId equals item.Id
                select new { Item = item.Nome, cota.Municipio, cota.Geres, cota.Competencia,
                    cota.Quantidade, cota.Usadas, Saldo = cota.Quantidade - cota.Usadas }).ToArray();
    }
}

public sealed class PainelService(IRepositorio repo, TimeProvider relogio)
{
    public static decimal? Dividir(int numerador, int denominador) =>
        denominador == 0 ? null : (decimal)numerador / denominador;

    public object Consultar(Sessao sessao, Guid? itemId, string? unidade, double validadeHoras)
    {
        var consulta = repo.Consultar<Indicador>();
        if (sessao.Perfil == Perfil.GestorGeres) consulta = consulta.Where(x => x.Geres == sessao.Territorio);
        if (sessao.Perfil == Perfil.OperadorUe) consulta = consulta.Where(x => x.Unidade == sessao.Territorio);
        if (sessao.Perfil == Perfil.OperadorSms) throw new UnauthorizedAccessException();
        if (itemId is { } id) consulta = consulta.Where(x => x.ItemId == id);
        if (!string.IsNullOrWhiteSpace(unidade)) consulta = consulta.Where(x => x.Unidade == unidade);
        var linhas = (from i in consulta
                      join item in repo.Consultar<ItemAgendamento>() on i.ItemId equals item.Id
                      select new { Item = item.Nome, i.Unidade, i.Geres, i.Oferta, i.Ocupacao, i.Fila, i.Faltas })
            .ToArray();
        var ultima = repo.Consultar<Carga>().OrderByDescending(x => x.Instante)
            .Select(x => (DateTimeOffset?)x.Instante).FirstOrDefault();
        return new
        {
            UltimaCarga = ultima,
            Desatualizado = ultima is null || relogio.GetUtcNow() - ultima.Value > TimeSpan.FromHours(validadeHoras),
            Indicadores = linhas.Select(x => new
            {
                x.Item, x.Unidade, x.Geres, x.Oferta, x.Ocupacao, x.Fila, x.Faltas,
                VagasLivres = x.Oferta - x.Ocupacao,
                TaxaOcupacao = Dividir(x.Ocupacao, x.Oferta),
                PerdaPrimaria = Dividir(x.Oferta - x.Ocupacao, x.Oferta),
                PerdaSecundaria = Dividir(x.Faltas, x.Ocupacao)
            })
        };
    }
}
