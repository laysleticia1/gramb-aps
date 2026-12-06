using Gramb.Domain;

namespace Gramb.Application;

public sealed record FiltroCota(Guid? Item = null, DateOnly? Competencia = null, string? Territorio = null);
public sealed record CotaDto(string Item, Guid ItemId, string Geres, string? Municipio, DateOnly Competencia,
    int Quantidade, int Usadas, int Saldo);
public sealed record CotasDto(DateTimeOffset? UltimaSincronizacao, bool Desatualizada, DateOnly[] Competencias,
    string[] Territorios, CotaDto[] Cotas);

public sealed record LinhaCotaCmd(string Territorio, int Quantidade);
public sealed record CotasCmd(Guid ItemId, DateOnly Competencia, LinhaCotaCmd[] Linhas, bool Rascunho = false);
public sealed record LinhaCotaDto(string Territorio, int Quantidade, int? Proposta, int Usadas, int Anterior, int Demanda, int Distribuido);
public sealed record LiberacaoDto(Guid ItemId, DateOnly Competencia, int Oferta, int Liberado, int Saldo, LinhaCotaDto[] Linhas);
public sealed record DistribuicaoDto(Guid ItemId, DateOnly Competencia, string Geres, int CotaGeres, int Distribuido, int Saldo,
    LinhaCotaDto[] Linhas);

public sealed record RemanejamentoCmd(Guid ItemId, DateOnly Competencia, string Origem, string Destino, int Quantidade,
    string? Justificativa);
public sealed record SaldoCotaDto(string Territorio, string Geres, bool Regional, int Quantidade, int Usadas, int Disponivel);

/// <summary>Definição única de oferta e cota regional da RN07, usada por CotaService (UC19) e AgendaService (UC18, V27).</summary>
internal static class RegrasDeOferta
{
    /// <summary>Oferta do item no período: vagas disponíveis de agendas aceitas (lê o estado gravado).</summary>
    public static int Oferta(this IRepositorio repo, Guid item, DateOnly competencia) =>
        (from vaga in repo.Consultar<Vaga>()
         join agenda in repo.Consultar<Agenda>() on vaga.AgendaId equals agenda.Id
         where agenda.ItemId == item && agenda.Competencia == competencia && agenda.Status == StatusAgenda.Aceita &&
               vaga.Situacao == SituacaoVaga.Disponivel
         select vaga.Id).Count();

    /// <summary>Soma das cotas vigentes das Geres para o item e período (rascunhos não contam).</summary>
    public static int CotasDasGeres(this IRepositorio repo, Guid item, DateOnly competencia) =>
        repo.Consultar<Cota>().Where(x => x.ItemId == item && x.Competencia == competencia && x.Municipio == null)
            .Sum(x => x.Quantidade);
}

/// <summary>UC19–UC22 (Arquitetura 5.3: CotaService). RN07: Geres ≤ oferta; municípios ≤ cota da Geres; uso nunca acima da cota.</summary>
public sealed class CotaService(IRepositorio repo, EscopoPolicy escopo, PainelService painel, AuditoriaService auditoria,
    NotificacaoService notificacoes)
{
    // ---------- UC22 Remanejar vagas disponíveis ----------

    /// <summary>UC22 passo 1: saldos não utilizados por Geres (cota não distribuída) e por município (cota não usada).</summary>
    public SaldoCotaDto[] Saldos(Sessao sessao, Guid item, DateOnly competencia)
    {
        escopo.Exigir(sessao, Perfil.GestorGramb, Perfil.GestorGeres);
        var municipais = Municipais(item, competencia);
        var linhas = Regionais(item, competencia).Select(r =>
        {
            var distribuido = municipais.Where(m => m.Geres == r.Geres).Sum(m => m.Quantidade);
            return new SaldoCotaDto(r.Geres, r.Geres, true, r.Quantidade, distribuido, r.Quantidade - distribuido);
        }).Concat(municipais.Select(m => new SaldoCotaDto(m.Municipio!, m.Geres, false, m.Quantidade, m.Usadas, m.Quantidade - m.Usadas)));
        if (sessao.Perfil == Perfil.GestorGeres) linhas = linhas.Where(x => x.Geres == sessao.Territorio);
        return linhas.OrderBy(x => x.Geres).ThenBy(x => !x.Regional).ThenBy(x => x.Territorio).ToArray();
    }

    /// <summary>
    /// UC22: o Gestor GRAMB transfere saldo não usado entre Geres ou entre municípios (RF33). O total é preservado e a origem
    /// não fica negativa (RN07). Entre municípios de Geres diferentes, as cotas das Geres acompanham a transferência.
    /// </summary>
    public async Task<SaldoCotaDto[]> Remanejar(Sessao sessao, RemanejamentoCmd cmd, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.GestorGramb);
        if (string.IsNullOrWhiteSpace(cmd.Justificativa)) throw new RegraException("Informe a justificativa do remanejamento (RF33)."); // E3
        var regionais = Regionais(cmd.ItemId, cmd.Competencia);
        var municipais = Municipais(cmd.ItemId, cmd.Competencia);
        var (origemRegional, origemMunicipal, geresDestino) = ValidarMovimento(cmd, regionais, municipais);
        // RN07: cada movimento tira q da origem e soma q ao destino do mesmo nível, então o total do item é preservado.
        var envolvidas = new HashSet<string>();

        if (origemRegional is not null)
        {
            var destino = regionais.FirstOrDefault(x => x.Geres == cmd.Destino) ?? Nova(cmd.ItemId, cmd.Competencia, cmd.Destino, null);
            Mover(sessao, origemRegional, destino, cmd);
            envolvidas.UnionWith([origemRegional.Geres, destino.Geres]);
        }
        else
        {
            var destino = municipais.FirstOrDefault(x => x.Municipio == cmd.Destino) ?? Nova(cmd.ItemId, cmd.Competencia, geresDestino, cmd.Destino);
            if (origemMunicipal!.Geres != geresDestino)
            {
                var regionalOrigem = regionais.Single(x => x.Geres == origemMunicipal.Geres);
                var regionalDestino = regionais.FirstOrDefault(x => x.Geres == geresDestino) ?? Nova(cmd.ItemId, cmd.Competencia, geresDestino, null);
                Mover(sessao, regionalOrigem, regionalDestino, cmd);
            }
            Mover(sessao, origemMunicipal, destino, cmd);
            envolvidas.UnionWith([origemMunicipal.Geres, geresDestino]);
        }

        foreach (var geres in envolvidas) // UC22 passo 6
            notificacoes.Notificar(Perfil.GestorGeres, geres, "Remanejamento de cota",
                $"{cmd.Quantidade} vaga(s) de {cmd.Origem} para {cmd.Destino} ({cmd.Competencia:MM/yyyy}). Justificativa: {cmd.Justificativa!.Trim()}");
        await repo.Salvar(ct);
        return Saldos(sessao, cmd.ItemId, cmd.Competencia);
    }

    /// <summary>UC22 A1 e P-C12: o Gestor Geres sugere; o Gestor GRAMB aprova e executa [validar V19].</summary>
    public async Task Sugerir(Sessao sessao, RemanejamentoCmd cmd, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.GestorGeres);
        if (string.IsNullOrWhiteSpace(cmd.Justificativa)) throw new RegraException("Informe a justificativa da sugestão.");
        // V19: a sugestão segue as mesmas regras do remanejamento, para o Gestor GRAMB não receber algo que seria recusado.
        var (origemRegional, origemMunicipal, _) = ValidarMovimento(cmd, Regionais(cmd.ItemId, cmd.Competencia),
            Municipais(cmd.ItemId, cmd.Competencia));
        if ((origemRegional ?? origemMunicipal)!.Geres != sessao.Territorio) // RF16: só sugere a partir da própria Geres
            throw new UnauthorizedAccessException();
        var item = repo.Consultar<ItemAgendamento>().Where(x => x.Id == cmd.ItemId).Select(x => x.Nome).FirstOrDefault()
            ?? throw new RegraException("Item de agendamento inválido.");
        notificacoes.Notificar(Perfil.GestorGramb, null, "Sugestão de remanejamento",
            $"{sessao.Territorio} sugere mover {cmd.Quantidade} vaga(s) de {item} de {cmd.Origem} para {cmd.Destino} " +
            $"({cmd.Competencia:MM/yyyy}). Justificativa: {cmd.Justificativa.Trim()}");
        auditoria.Registrar(sessao.Login, "Sugerir remanejamento", cmd.ItemId, null, $"{cmd.Origem} → {cmd.Destino}: {cmd.Quantidade}");
        await repo.Salvar(ct);
    }

    /// <summary>
    /// UC22 E1: quantidade positiva, origem ≠ destino, mesmo nível (Geres→Geres ou município→município) e origem com saldo
    /// não distribuído (Geres) ou não usado (município). Devolve a cota de origem e a Geres do destino.
    /// </summary>
    private (Cota? OrigemRegional, Cota? OrigemMunicipal, string GeresDestino) ValidarMovimento(RemanejamentoCmd cmd,
        Cota[] regionais, Cota[] municipais)
    {
        if (cmd.Quantidade <= 0) throw new RegraException("Informe uma quantidade positiva.");
        if (cmd.Origem == cmd.Destino) throw new RegraException("Origem e destino devem ser diferentes.");
        var origemRegional = regionais.FirstOrDefault(x => x.Geres == cmd.Origem);
        var origemMunicipal = municipais.FirstOrDefault(x => x.Municipio == cmd.Origem);
        if (origemRegional is null && origemMunicipal is null) throw new RegraException("A origem não tem cota nesse item e período.");

        if (origemRegional is not null)
        {
            if (!GeresConhecidas().Contains(cmd.Destino)) throw new RegraException("Remaneje entre Geres ou entre municípios.");
            var distribuido = municipais.Where(x => x.Geres == origemRegional.Geres).Sum(x => x.Quantidade);
            if (cmd.Quantidade > origemRegional.Quantidade - distribuido) // E1
                throw new RegraException($"A {cmd.Origem} só tem {origemRegional.Quantidade - distribuido} vaga(s) não distribuída(s).");
            return (origemRegional, null, cmd.Destino);
        }

        var geresDestino = ReferenciaDemo.MunicipiosPorGeres.FirstOrDefault(x => x.Value.Contains(cmd.Destino)).Key
            ?? municipais.FirstOrDefault(x => x.Municipio == cmd.Destino)?.Geres
            ?? throw new RegraException("Remaneje entre Geres ou entre municípios.");
        if (cmd.Quantidade > origemMunicipal!.Quantidade - origemMunicipal.Usadas) // E1
            throw new RegraException($"{cmd.Origem} só tem {origemMunicipal.Quantidade - origemMunicipal.Usadas} vaga(s) não usada(s).");
        return (null, origemMunicipal, geresDestino);
    }

    private void Mover(Sessao sessao, Cota origem, Cota destino, RemanejamentoCmd cmd)
    {
        var antes = $"{origem.Municipio ?? origem.Geres} {origem.Quantidade}; {destino.Municipio ?? destino.Geres} {destino.Quantidade}";
        origem.Definir(origem.Quantidade - cmd.Quantidade);
        destino.Definir(destino.Quantidade + cmd.Quantidade);
        auditoria.Registrar(sessao.Login, "Remanejar cota", origem.Id, antes,
            $"{origem.Municipio ?? origem.Geres} {origem.Quantidade}; {destino.Municipio ?? destino.Geres} {destino.Quantidade}; " +
            $"justificativa: {cmd.Justificativa!.Trim()}");
    }

    private Cota Nova(Guid item, DateOnly competencia, string geres, string? municipio)
    {
        var cota = new Cota(Guid.NewGuid(), item, geres, municipio, competencia, 0);
        repo.Adicionar(cota);
        return cota;
    }

    // ---------- UC19 Liberar cotas às Geres ----------

    /// <summary>UC19 passo 2: oferta do item no período, saldo e cota de cada Geres (com a do período anterior, A1).</summary>
    public LiberacaoDto Liberacao(Sessao sessao, Guid item, DateOnly competencia)
    {
        escopo.Exigir(sessao, Perfil.GestorGramb);
        var oferta = Oferta(item, competencia);
        var regionais = Regionais(item, competencia);
        var anteriores = Regionais(item, competencia.AddMonths(-1));
        var municipais = Municipais(item, competencia);
        var linhas = GeresConhecidas().Select(g =>
        {
            var cota = regionais.FirstOrDefault(x => x.Geres == g);
            return new LinhaCotaDto(g, cota?.Quantidade ?? 0, cota?.QuantidadeProposta,
                municipais.Where(x => x.Geres == g).Sum(x => x.Usadas), anteriores.FirstOrDefault(x => x.Geres == g)?.Quantidade ?? 0,
                0, municipais.Where(x => x.Geres == g).Sum(x => x.Quantidade));
        }).ToArray();
        var liberado = regionais.Sum(x => x.Quantidade);
        return new(item, competencia, oferta, liberado, oferta - liberado, linhas);
    }

    public async Task<LiberacaoDto> Liberar(Sessao sessao, CotasCmd cmd, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.GestorGramb);
        var conhecidas = GeresConhecidas();
        Validar(cmd, conhecidas, "Geres");
        var regionais = Regionais(cmd.ItemId, cmd.Competencia);
        var municipais = Municipais(cmd.ItemId, cmd.Competencia);
        var oferta = Oferta(cmd.ItemId, cmd.Competencia);
        var total = cmd.Linhas.Sum(x => x.Quantidade) +
            regionais.Where(x => cmd.Linhas.All(l => l.Territorio != x.Geres)).Sum(x => x.Quantidade);
        if (total > oferta) // UC19 E1 / RN07
            throw new RegraException($"A soma das cotas ({total}) excede a oferta do item ({oferta}) em {total - oferta} vaga(s).");

        foreach (var linha in cmd.Linhas)
        {
            var distribuido = municipais.Where(x => x.Geres == linha.Territorio).Sum(x => x.Quantidade);
            if (!cmd.Rascunho && linha.Quantidade < distribuido)
                throw new RegraException($"A cota da {linha.Territorio} não pode ficar abaixo das {distribuido} vaga(s) já distribuídas aos municípios.");
            var cota = regionais.FirstOrDefault(x => x.Geres == linha.Territorio) ?? Nova(cmd, linha.Territorio, null);
            Aplicar(sessao, cota, linha.Quantidade, cmd.Rascunho, "Liberar cota à Geres");
        }
        await repo.Salvar(ct);
        return Liberacao(sessao, cmd.ItemId, cmd.Competencia);
    }

    // ---------- UC20 Distribuir cotas aos municípios ----------

    /// <summary>UC20 passo 2: cota da Geres, municípios da região e a demanda de cada um.</summary>
    public DistribuicaoDto Distribuicao(Sessao sessao, Guid item, DateOnly competencia)
    {
        escopo.Exigir(sessao, Perfil.GestorGeres);
        var geres = sessao.Territorio ?? throw new UnauthorizedAccessException();
        var regional = Regionais(item, competencia).FirstOrDefault(x => x.Geres == geres);
        var municipais = Municipais(item, competencia).Where(x => x.Geres == geres).ToArray();
        var anteriores = Municipais(item, competencia.AddMonths(-1)).Where(x => x.Geres == geres).ToArray();
        var linhas = MunicipiosDa(geres).Select(m =>
        {
            var cota = municipais.FirstOrDefault(x => x.Municipio == m);
            return new LinhaCotaDto(m, cota?.Quantidade ?? 0, cota?.QuantidadeProposta, cota?.Usadas ?? 0,
                anteriores.FirstOrDefault(x => x.Municipio == m)?.Quantidade ?? 0, Demanda(item, m), 0);
        }).ToArray();
        var distribuido = municipais.Sum(x => x.Quantidade);
        var cotaGeres = regional?.Quantidade ?? 0;
        return new(item, competencia, geres, cotaGeres, distribuido, cotaGeres - distribuido, linhas);
    }

    public async Task<DistribuicaoDto> Distribuir(Sessao sessao, CotasCmd cmd, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.GestorGeres);
        var geres = sessao.Territorio ?? throw new UnauthorizedAccessException();
        var regional = Regionais(cmd.ItemId, cmd.Competencia).FirstOrDefault(x => x.Geres == geres && x.Quantidade > 0)
            ?? throw new RegraException("Não há cota liberada à sua Geres para esse item e período (UC19).");
        foreach (var linha in cmd.Linhas.Where(l => !MunicipiosDa(geres).Contains(l.Territorio)))
            throw new RegraException($"{linha.Territorio} não pertence à {geres}; a linha foi recusada."); // UC20 E2
        Validar(cmd, MunicipiosDa(geres), "município");
        var municipais = Municipais(cmd.ItemId, cmd.Competencia).Where(x => x.Geres == geres).ToArray();
        var total = cmd.Linhas.Sum(x => x.Quantidade) +
            municipais.Where(x => cmd.Linhas.All(l => l.Territorio != x.Municipio)).Sum(x => x.Quantidade);
        if (total > regional.Quantidade) // UC20 E1 / RN07
            throw new RegraException($"A soma dos municípios ({total}) excede a cota da Geres ({regional.Quantidade}) em " +
                $"{total - regional.Quantidade} vaga(s).");
        foreach (var linha in cmd.Linhas)
        {
            var cota = municipais.FirstOrDefault(x => x.Municipio == linha.Territorio) ?? Nova(cmd, geres, linha.Territorio);
            Aplicar(sessao, cota, linha.Quantidade, cmd.Rascunho, "Distribuir cota ao município");
        }
        await repo.Salvar(ct);
        return Distribuicao(sessao, cmd.ItemId, cmd.Competencia);
    }

    // ---------- apoio ----------

    private static void Validar(CotasCmd cmd, string[] territorios, string tipo)
    {
        if (cmd.Linhas.Length == 0) throw new RegraException("Informe ao menos uma cota.");
        if (cmd.Linhas.Select(x => x.Territorio).Distinct().Count() != cmd.Linhas.Length)
            throw new RegraException($"O mesmo {tipo} aparece mais de uma vez.");
        var desconhecido = cmd.Linhas.FirstOrDefault(x => !territorios.Contains(x.Territorio));
        if (desconhecido is not null) throw new RegraException($"{tipo} desconhecido: {desconhecido.Territorio}.");
        if (cmd.Linhas.Any(x => x.Quantidade < 0)) throw new RegraException("A cota não pode ser negativa.");
    }

    private void Aplicar(Sessao sessao, Cota cota, int quantidade, bool rascunho, string operacao)
    {
        var anterior = $"{cota.Quantidade}" + (cota.QuantidadeProposta is { } p ? $" (rascunho {p})" : "");
        if (rascunho) cota.Propor(quantidade); else cota.Definir(quantidade);
        auditoria.Registrar(sessao.Login, operacao + (rascunho ? " (rascunho)" : ""), cota.Id, anterior,
            $"{cota.Municipio ?? cota.Geres} · {cota.Competencia:MM/yyyy}: {quantidade}");
    }

    private Cota Nova(CotasCmd cmd, string geres, string? municipio)
    {
        var cota = new Cota(Guid.NewGuid(), cmd.ItemId, geres, municipio, cmd.Competencia, 0);
        repo.Adicionar(cota);
        return cota;
    }

    private int Oferta(Guid item, DateOnly competencia) => repo.Oferta(item, competencia);

    private Cota[] Regionais(Guid item, DateOnly competencia) => repo.Consultar<Cota>()
        .Where(x => x.ItemId == item && x.Competencia == competencia && x.Municipio == null).ToArray();

    private Cota[] Municipais(Guid item, DateOnly competencia) => repo.Consultar<Cota>()
        .Where(x => x.ItemId == item && x.Competencia == competencia && x.Municipio != null).ToArray();

    private string[] GeresConhecidas() => ReferenciaDemo.MunicipiosPorGeres.Keys
        .Concat(repo.Consultar<Cota>().Select(x => x.Geres).Distinct().ToArray()).Distinct().Order().ToArray();

    private string[] MunicipiosDa(string geres) => ReferenciaDemo.MunicipiosPorGeres.GetValueOrDefault(geres, [])
        .Concat(repo.Consultar<Cota>().Where(x => x.Geres == geres && x.Municipio != null).Select(x => x.Municipio!).Distinct().ToArray())
        .Distinct().Order().ToArray();

    /// <summary>UC20 passo 2: demanda do município = solicitações aguardando avaliação e pacientes na fila do item.</summary>
    private int Demanda(Guid item, string municipio) =>
        repo.Consultar<EntradaFila>().Count(x => x.ItemId == item && x.Municipio == municipio && x.Ativa) +
        repo.Consultar<Solicitacao>().Count(x => x.ItemId == item && x.Municipio == municipio && x.Estado == Estado.AguardandoAvaliacao);

    // ---------- UC21 Consultar cotas ----------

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
