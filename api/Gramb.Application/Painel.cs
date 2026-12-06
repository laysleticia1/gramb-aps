using Gramb.Domain;

namespace Gramb.Application;

// ---------- DTOs do módulo Painel: só dados agregados, nenhum campo de paciente (RNF04, D10) ----------

public sealed record FiltroPainel(Guid? Item = null, string? Geres = null, string? Unidade = null, DateOnly? Competencia = null,
    DateOnly? De = null, DateOnly? Ate = null);

public sealed record IndicadorDto(Guid ItemId, string Item, string Unidade, string Geres, DateOnly Competencia,
    int ListaTotal, int Oferta, int Ocupacao, int Demanda, int Fila, int Faltas, int Realizados, int Entradas, int Saidas,
    int VagasLivres, decimal? TaxaOcupacao, decimal? Cobertura, decimal? PressaoFila, decimal? PerdaPrimaria,
    decimal? PerdaSecundaria, decimal? OfertaVersusFila, decimal? MesesParaZerar, int CrescimentoMensal,
    bool OfertaInsuficiente, decimal? PrazoRealista, decimal? Score, Faixa? Faixa, Diagnostico? Diagnostico, bool Critico)
{
    public static IndicadorDto De(Indicador x, string item) => new(x.ItemId, item, x.Unidade, x.Geres, x.Competencia,
        x.ListaTotal, x.Oferta, x.Ocupacao, x.Demanda, x.Fila, x.Faltas, x.Realizados, x.Entradas, x.Saidas,
        x.VagasLivres, x.TaxaOcupacao, x.Cobertura, x.PressaoFila, x.PerdaPrimaria, x.PerdaSecundaria,
        x.OfertaVersusFila, x.MesesParaZerar, x.CrescimentoMensal, x.OfertaInsuficiente, x.PrazoRealista,
        x.Score, x.Faixa, x.Diagnostico, x.Critico);
}

public sealed record PainelDto(DateTimeOffset? UltimaCarga, bool Desatualizado, DateOnly? Competencia,
    IndicadorDto[] Indicadores, IndicadorDto? Total);
public sealed record OpcoesPainelDto(Item[] Itens, string[] Geres, string[] Unidades, DateOnly[] Competencias);
public sealed record Item(Guid Id, string Nome);
public sealed record HistoricoDto(DateTimeOffset? UltimaCarga, IndicadorDto[] Meses);
public sealed record MediasFilaDto(DateTimeOffset? UltimaCarga, int Meses, decimal? MediaEntradas, decimal? MediaSaidas,
    IndicadorDto[] Linhas);
public sealed record UnidadeOfertaDto(string Unidade, int ListaTotal, int Oferta, int Ocupacao);
public sealed record GeresOfertaDto(string Geres, int ListaTotal, int Oferta, int Ocupacao, UnidadeOfertaDto[] Unidades);
public sealed record OfertaTerritorialDto(DateTimeOffset? UltimaCarga, DateOnly? Competencia, int ListaTotal, int Oferta,
    GeresOfertaDto[] Regioes);
public sealed record PerdaDto(string Item, string Geres, string Unidade, int Oferta, int Ocupacao, int Faltas, int Realizados,
    decimal? PerdaPrimaria, decimal? PerdaSecundaria, bool SemRegistroAtendimento);
public sealed record PerdasDto(DateTimeOffset? UltimaCarga, DateOnly? De, DateOnly? Ate, PerdaDto[] Linhas);
public sealed record DiagnosticoDto(DateTimeOffset? UltimaCarga, bool Desatualizado, Limiares Limiares, FaixasRisco Faixas,
    IndicadorDto[] Indicadores);
public sealed record LimiaresDto(decimal OcupacaoMinima, decimal CoberturaMaxima, decimal OcupacaoMinimaPadrao,
    decimal CoberturaMaximaPadrao, decimal OcupacaoMinimaDe, decimal OcupacaoMinimaAte, decimal CoberturaMaximaDe,
    decimal CoberturaMaximaAte, string? AtualizadoPor, DateTimeOffset? AtualizadoEm);
public sealed record LimiaresCmd(decimal? OcupacaoMinima, decimal? CoberturaMaxima, bool RestaurarPadroes = false);
public sealed record AlertaDto(Guid Id, string Item, string Unidade, string Geres, DateOnly Competencia, decimal? Score,
    Faixa? Faixa, Diagnostico? Diagnostico, DateTimeOffset CriadoEm, DateTimeOffset? LidoEm);
public sealed record AlertasDto(DateTimeOffset? UltimaCarga, int NaoAvaliados, AlertaDto[] Alertas);

/// <summary>Controle de painel, médias, oferta, perdas e projeção (Arquitetura 5.3). Só lê Indicador (AD09).</summary>
public sealed class PainelService(IRepositorio repo, EscopoPolicy escopo, AuditoriaService auditoria,
    ParametroService parametros, TimeProvider relogio)
{
    public static decimal? Dividir(int numerador, int denominador) => Indicador.Dividir(numerador, denominador);

    /// <summary>RF15: data da última carga bem-sucedida (uma falha mantém a última válida, UC09 E1).</summary>
    public DateTimeOffset? UltimaCarga() => repo.Consultar<Carga>().Where(x => x.Resultado != ResultadoCarga.Falha)
        .OrderByDescending(x => x.Instante).Select(x => (DateTimeOffset?)x.Instante).FirstOrDefault();

    /// <summary>RN05/RF24: desatualizado quando a última carga passa do limite (P-C06).</summary>
    public bool Desatualizado(DateTimeOffset? ultima) =>
        ultima is null || relogio.GetUtcNow() - ultima.Value > parametros.LimiteDesatualizacao;

    /// <summary>UC02: aplica escopo do perfil e filtros por interseção (A2); filtro fora do escopo é negado e registrado (E2).</summary>
    public async Task<IQueryable<Indicador>> Recorte(Sessao sessao, FiltroPainel filtro, CancellationToken ct)
    {
        if (!escopo.FiltroPermitido(sessao, filtro.Geres, filtro.Unidade))
        {
            auditoria.Registrar(sessao.Login, "Filtro do painel fora do escopo", Guid.Empty, null,
                $"Geres={filtro.Geres}; Unidade={filtro.Unidade}");
            await repo.Salvar(ct);
            throw new UnauthorizedAccessException();
        }
        var consulta = escopo.Indicadores(sessao, repo.Consultar<Indicador>());
        if (filtro.Item is { } item) consulta = consulta.Where(x => x.ItemId == item);
        if (!string.IsNullOrWhiteSpace(filtro.Geres)) consulta = consulta.Where(x => x.Geres == filtro.Geres);
        if (!string.IsNullOrWhiteSpace(filtro.Unidade)) consulta = consulta.Where(x => x.Unidade == filtro.Unidade);
        return consulta;
    }

    public OpcoesPainelDto Opcoes(Sessao sessao)
    {
        var consulta = escopo.Indicadores(sessao, repo.Consultar<Indicador>());
        var itens = consulta.Select(x => x.ItemId).Distinct().ToArray();
        return new(repo.Consultar<ItemAgendamento>().Where(x => itens.Contains(x.Id)).OrderBy(x => x.Nome)
                .Select(x => new Item(x.Id, x.Nome)).ToArray(),
            consulta.Select(x => x.Geres).Distinct().OrderBy(x => x).ToArray(),
            consulta.Select(x => x.Unidade).Distinct().OrderBy(x => x).ToArray(),
            consulta.Select(x => x.Competencia).Distinct().OrderByDescending(x => x).ToArray());
    }

    /// <summary>UC01 (com UC02, UC04, UC11 e UC13): indicadores de uma competência e total do recorte (RF01).</summary>
    public async Task<PainelDto> Consultar(Sessao sessao, FiltroPainel filtro, CancellationToken ct)
    {
        var consulta = await Recorte(sessao, filtro, ct);
        var competencia = filtro.Competencia ?? consulta.Select(x => (DateOnly?)x.Competencia).Max();
        var linhas = Linhas(consulta.Where(x => x.Competencia == competencia));
        var ultima = UltimaCarga();
        return new(ultima, Desatualizado(ultima), competencia, linhas,
            linhas.Length == 0 ? null : Somar(linhas, "Total do recorte", competencia!.Value));
    }

    /// <summary>UC03: histórico mensal de oferta, fila e perdas de uma especialidade, em ordem cronológica (RF06).</summary>
    public async Task<HistoricoDto> Historico(Sessao sessao, FiltroPainel filtro, CancellationToken ct)
    {
        var (de, ate) = Periodo(filtro);
        var consulta = (await Recorte(sessao, filtro, ct)).Where(x => x.Competencia >= de && x.Competencia <= ate);
        var meses = Linhas(consulta).GroupBy(x => x.Competencia).OrderBy(x => x.Key)
            .Select(g => Somar(g.ToArray(), g.First().Item, g.Key)).ToArray();
        return new(UltimaCarga(), meses);
    }

    /// <summary>UC05: médias mensais de entradas (autorizadas) e saídas (marcadas) da fila (RF10, RN01).</summary>
    public async Task<MediasFilaDto> MediasFila(Sessao sessao, FiltroPainel filtro, CancellationToken ct)
    {
        var historico = await Historico(sessao, filtro, ct);
        var meses = historico.Meses.Length;
        return new(historico.UltimaCarga, meses,
            meses == 0 ? null : Math.Round((decimal)historico.Meses.Sum(x => x.Entradas) / meses, 2),
            meses == 0 ? null : Math.Round((decimal)historico.Meses.Sum(x => x.Saidas) / meses, 2),
            historico.Meses);
    }

    /// <summary>UC11: lista total e oferta por Geres (RF03) e por unidade executante (RF04).</summary>
    public async Task<OfertaTerritorialDto> OfertaTerritorial(Sessao sessao, FiltroPainel filtro, CancellationToken ct)
    {
        var painel = await Consultar(sessao, filtro, ct);
        var regioes = painel.Indicadores.GroupBy(x => x.Geres).OrderBy(x => x.Key).Select(g => new GeresOfertaDto(g.Key,
            g.Sum(x => x.ListaTotal), g.Sum(x => x.Oferta), g.Sum(x => x.Ocupacao),
            g.GroupBy(x => x.Unidade).OrderBy(x => x.Key).Select(u => new UnidadeOfertaDto(u.Key,
                u.Sum(x => x.ListaTotal), u.Sum(x => x.Oferta), u.Sum(x => x.Ocupacao))).ToArray())).ToArray();
        return new(painel.UltimaCarga, painel.Competencia, regioes.Sum(x => x.ListaTotal), regioes.Sum(x => x.Oferta), regioes);
    }

    /// <summary>UC12: perdas primária e secundária no período (RF18, RF19); E2 aponta unidade sem registro de atendimento (RN11).</summary>
    public async Task<PerdasDto> Perdas(Sessao sessao, FiltroPainel filtro, CancellationToken ct)
    {
        var (de, ate) = Periodo(filtro);
        var linhas = Linhas((await Recorte(sessao, filtro, ct)).Where(x => x.Competencia >= de && x.Competencia <= ate))
            .GroupBy(x => new { x.Item, x.Geres, x.Unidade }).OrderBy(x => x.Key.Item).ThenBy(x => x.Key.Unidade)
            .Select(g =>
            {
                int oferta = g.Sum(x => x.Oferta), ocupacao = g.Sum(x => x.Ocupacao), faltas = g.Sum(x => x.Faltas),
                    realizados = g.Sum(x => x.Realizados);
                return new PerdaDto(g.Key.Item, g.Key.Geres, g.Key.Unidade, oferta, ocupacao, faltas, realizados,
                    Dividir(oferta - ocupacao, oferta), Dividir(faltas, ocupacao), ocupacao > 0 && faltas + realizados == 0);
            }).ToArray();
        return new(UltimaCarga(), de, ate, linhas);
    }

    private (DateOnly De, DateOnly Ate) Periodo(FiltroPainel filtro)
    {
        var ate = filtro.Ate ?? parametros.Competencia(relogio.GetUtcNow());
        var de = filtro.De ?? ate.AddMonths(-parametros.Valores.MesesHistorico);
        if (de > ate) throw new RegraException("O início do período deve ser anterior ao fim.");
        return (de, ate);
    }

    public IndicadorDto[] Linhas(IQueryable<Indicador> consulta)
    {
        var nomes = repo.Consultar<ItemAgendamento>().ToDictionary(x => x.Id, x => x.Nome);
        return consulta.ToArray().OrderBy(x => nomes.GetValueOrDefault(x.ItemId)).ThenBy(x => x.Geres).ThenBy(x => x.Unidade)
            .Select(x => IndicadorDto.De(x, nomes.GetValueOrDefault(x.ItemId, "—"))).ToArray();
    }

    /// <summary>Agrega linhas e recalcula as razões pela RN01 (os totais batem com a soma das linhas, RF01).</summary>
    public IndicadorDto Somar(IndicadorDto[] linhas, string nome, DateOnly competencia)
    {
        var total = new Indicador(Guid.Empty, linhas.Select(x => x.ItemId).Distinct().Count() == 1 ? linhas[0].ItemId : Guid.Empty,
            linhas.Select(x => x.Unidade).Distinct().Count() == 1 ? linhas[0].Unidade : "Todas",
            linhas.Select(x => x.Geres).Distinct().Count() == 1 ? linhas[0].Geres : "Todas", competencia);
        total.Atualizar(linhas.Sum(x => x.ListaTotal), linhas.Sum(x => x.Oferta), linhas.Sum(x => x.Ocupacao),
            linhas.Sum(x => x.Demanda), linhas.Sum(x => x.Fila), linhas.Sum(x => x.Faltas), linhas.Sum(x => x.Realizados),
            linhas.Sum(x => x.Entradas), linhas.Sum(x => x.Saidas));
        total.Classificar(parametros.Faixas, parametros.Vigentes(repo));
        return IndicadorDto.De(total, nome);
    }
}

/// <summary>UC04: score de risco (RN02) e diagnóstico assistencial (RN03) com os limiares vigentes.</summary>
public sealed class DiagnosticoService(PainelService painel, IRepositorio repo, ParametroService parametros)
{
    public async Task<DiagnosticoDto> Consultar(Sessao sessao, FiltroPainel filtro, CancellationToken ct)
    {
        var dados = await painel.Consultar(sessao, filtro, ct);
        return new(dados.UltimaCarga, dados.Desatualizado, parametros.Vigentes(repo), parametros.Faixas, dados.Indicadores);
    }
}

/// <summary>UC06: limiares de ocupação mínima e cobertura máxima, só para o Gestor GRAMB, auditados (RNF11).</summary>
public sealed class LimiarService(IRepositorio repo, EscopoPolicy escopo, AuditoriaService auditoria,
    ParametroService parametros, CargaCmceService carga, TimeProvider relogio)
{
    public LimiaresDto Obter(Sessao sessao)
    {
        escopo.Exigir(sessao, Perfil.GestorGramb, Perfil.GestorGeres);
        var vigentes = parametros.Vigentes(repo);
        var ultima = repo.Consultar<Limiar>().Where(x => x.AtualizadoEm != null).OrderByDescending(x => x.AtualizadoEm).FirstOrDefault();
        var p = parametros.Valores;
        return new(vigentes.OcupacaoMinima, vigentes.CoberturaMaxima, p.OcupacaoMinimaPadrao, p.CoberturaMaximaPadrao,
            p.OcupacaoMinimaPermitidaDe, p.OcupacaoMinimaPermitidaAte, p.CoberturaMaximaPermitidaDe, p.CoberturaMaximaPermitidaAte,
            ultima?.AtualizadoPor, ultima?.AtualizadoEm);
    }

    public async Task<LimiaresDto> Atualizar(Sessao sessao, LimiaresCmd cmd, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.GestorGramb);
        var p = parametros.Valores;
        var ocupacao = cmd.RestaurarPadroes ? p.OcupacaoMinimaPadrao : cmd.OcupacaoMinima
            ?? throw new RegraException("Informe o limiar de ocupação mínima.");
        var cobertura = cmd.RestaurarPadroes ? p.CoberturaMaximaPadrao : cmd.CoberturaMaxima
            ?? throw new RegraException("Informe o limiar de cobertura máxima.");
        var agora = relogio.GetUtcNow();
        var anteriores = parametros.Vigentes(repo);

        Gravar(Limiar.OcupacaoMinima, ocupacao, p.OcupacaoMinimaPermitidaDe, p.OcupacaoMinimaPermitidaAte);
        Gravar(Limiar.CoberturaMaxima, cobertura, p.CoberturaMaximaPermitidaDe, p.CoberturaMaximaPermitidaAte);
        var novos = new Limiares(ocupacao, cobertura);
        carga.Reclassificar(limiares: novos);
        auditoria.Registrar(sessao.Login, cmd.RestaurarPadroes ? "Restaurar limiares padrão" : "Configurar limiares", Guid.Empty,
            $"ocupação {anteriores.OcupacaoMinima}; cobertura {anteriores.CoberturaMaxima}",
            $"ocupação {ocupacao}; cobertura {cobertura}");
        await repo.Salvar(ct);
        return Obter(sessao);

        void Gravar(string nome, decimal valor, decimal minimo, decimal maximo)
        {
            var limiar = repo.Consultar<Limiar>().SingleOrDefault(x => x.Nome == nome);
            if (limiar is null)
            {
                limiar = new Limiar(Guid.NewGuid(), nome, valor);
                repo.Adicionar(limiar);
            }
            limiar.Atualizar(valor, minimo, maximo, sessao.Login, agora);
        }
    }
}

/// <summary>UC07: o Temporizador gera alertas após cada carga (AD10); o gestor do escopo consulta e lê (P-C05).</summary>
public sealed class AlertaService(IRepositorio repo, EscopoPolicy escopo, ParametroService parametros, TimeProvider relogio)
{
    public async Task Gerar(CancellationToken ct)
    {
        var carga = repo.Consultar<Carga>().Where(x => x.Resultado != ResultadoCarga.Falha)
            .OrderByDescending(x => x.Instante).FirstOrDefault();
        if (carga is null) return;
        var competencia = parametros.Competencia(carga.Instante);
        var criticos = repo.Consultar<Indicador>().Where(x => x.Competencia == competencia).ToArray().Where(x => x.Critico);
        var existentes = repo.Consultar<Alerta>().Where(x => x.CargaId == carga.Id)
            .Select(x => new { x.ItemId, x.Unidade, x.Geres }).ToHashSet();
        var novos = 0;
        foreach (var x in criticos.Where(x => !existentes.Contains(new { x.ItemId, x.Unidade, x.Geres })))
        {
            repo.Adicionar(new Alerta(Guid.NewGuid(), carga.Id, x.ItemId, x.Unidade, x.Geres, x.Competencia, x.Score, x.Faixa,
                x.Diagnostico, relogio.GetUtcNow()));
            novos++;
        }
        if (novos > 0) await repo.Salvar(ct);
    }

    public AlertasDto Listar(Sessao sessao)
    {
        escopo.Exigir(sessao, Perfil.GestorGramb, Perfil.GestorGeres);
        var carga = repo.Consultar<Carga>().Where(x => x.Resultado != ResultadoCarga.Falha)
            .OrderByDescending(x => x.Instante).FirstOrDefault();
        var consulta = Escopo(sessao, repo.Consultar<Alerta>());
        var nomes = repo.Consultar<ItemAgendamento>().ToDictionary(x => x.Id, x => x.Nome);
        var alertas = consulta.OrderByDescending(x => x.CriadoEm).Take(200).ToArray()
            .Select(x => new AlertaDto(x.Id, nomes.GetValueOrDefault(x.ItemId, "—"), x.Unidade, x.Geres, x.Competencia,
                x.Score, x.Faixa, x.Diagnostico, x.CriadoEm, x.LidoEm)).ToArray();
        var competencia = carga is null ? default : parametros.Competencia(carga.Instante);
        var naoAvaliados = carga is null ? 0 : escopo.Indicadores(sessao, repo.Consultar<Indicador>())
            .Count(x => x.Competencia == competencia && x.Score == null && x.Diagnostico == null);
        return new(carga?.Instante, naoAvaliados, alertas);
    }

    public async Task<AlertaDto> Abrir(Sessao sessao, Guid id, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.GestorGramb, Perfil.GestorGeres);
        var alerta = Escopo(sessao, repo.Consultar<Alerta>()).SingleOrDefault(x => x.Id == id)
            ?? throw new RegraException("Alerta indisponível no seu escopo.");
        alerta.Ler(sessao.Login, relogio.GetUtcNow());
        await repo.Salvar(ct);
        var item = repo.Consultar<ItemAgendamento>().Where(x => x.Id == alerta.ItemId).Select(x => x.Nome).FirstOrDefault() ?? "—";
        return new(alerta.Id, item, alerta.Unidade, alerta.Geres, alerta.Competencia, alerta.Score, alerta.Faixa,
            alerta.Diagnostico, alerta.CriadoEm, alerta.LidoEm);
    }

    private static IQueryable<Alerta> Escopo(Sessao sessao, IQueryable<Alerta> consulta) =>
        sessao.Perfil == Perfil.GestorGeres ? consulta.Where(x => x.Geres == sessao.Territorio) : consulta;
}

// ---------- UC08: exportação só com dados agregados (AD11, RNF04) ----------

public sealed record RelatorioPainel(string Titulo, string Escopo, string Filtros, DateOnly? Competencia,
    DateTimeOffset? UltimaCarga, DateTimeOffset GeradoEm, IndicadorDto[] Linhas, IndicadorDto? Total);
public sealed record ArquivoExportado(string Nome, string TipoConteudo, byte[] Conteudo);

/// <summary>Adaptadores de formato (QuestPDF e ClosedXML na Infrastructure).</summary>
public interface IExportador
{
    string Formato { get; }
    string TipoConteudo { get; }
    string Extensao { get; }
    byte[] Gerar(RelatorioPainel relatorio);
}

public sealed class ExportacaoService(PainelService painel, IEnumerable<IExportador> exportadores, IRepositorio repo,
    AuditoriaService auditoria, TimeProvider relogio)
{
    public string[] Formatos => exportadores.Select(x => x.Formato).ToArray();

    public async Task<ArquivoExportado> Exportar(Sessao sessao, FiltroPainel filtro, string formato, CancellationToken ct)
    {
        var exportador = exportadores.FirstOrDefault(x => x.Formato.Equals(formato, StringComparison.OrdinalIgnoreCase))
            ?? throw new RegraException("Formato de exportação indisponível.");
        var dados = await painel.Consultar(sessao, filtro, ct);
        if (dados.Indicadores.Length == 0)
            throw new RegraException("Não há dados no recorte escolhido; nenhum arquivo foi gerado.");
        var nomeItem = filtro.Item is { } id ? dados.Indicadores.FirstOrDefault(x => x.ItemId == id)?.Item : null;
        var relatorio = new RelatorioPainel("Painel de gestão da oferta ambulatorial",
            sessao.Territorio ?? "Estadual",
            $"Especialidade: {nomeItem ?? "todas"} · Geres: {filtro.Geres ?? "todas"} · Unidade: {filtro.Unidade ?? "todas"}",
            dados.Competencia, dados.UltimaCarga, relogio.GetUtcNow(), dados.Indicadores, dados.Total);
        byte[] conteudo;
        try { conteudo = exportador.Gerar(relatorio); }
        catch (Exception) { throw new RegraException("Falha ao gerar o arquivo. Tente novamente."); }
        auditoria.Registrar(sessao.Login, "Exportar painel", Guid.Empty, null, $"{exportador.Formato}; {relatorio.Filtros}");
        await repo.Salvar(ct);
        return new($"painel-gramb-{dados.Competencia:yyyy-MM}.{exportador.Extensao}", exportador.TipoConteudo, conteudo);
    }
}
