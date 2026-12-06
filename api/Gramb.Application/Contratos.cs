using Gramb.Domain;

namespace Gramb.Application;

public interface IRepositorio
{
    IQueryable<T> Consultar<T>() where T : class;
    void Adicionar<T>(T entidade) where T : class;
    void Remover<T>(T entidade) where T : class;
    Task Salvar(CancellationToken ct = default);
    /// <summary>Executa várias gravações numa única transação (tudo ou nada, RNF13).</summary>
    Task Transacao(Func<Task> acao, CancellationToken ct = default);
}

public interface ICmceGateway
{
    IReadOnlyList<ItemAgendamento> LerItens();
    /// <summary>Lote do movimento mensal agregado do CMCE por item e unidade (UC09, AD09).</summary>
    LoteCmce LerMovimentos(DateOnly competenciaAtual, int meses);
    Task Enviar(OutboxSync evento, CancellationToken ct);
}

/// <summary>Lote recebido do CMCE; a versão identifica o layout acordado (P-C02). Layout desconhecido = falha de estrutura.</summary>
public sealed record LoteCmce(string? Versao, IReadOnlyList<MovimentoCmce>? Movimentos)
{
    public const string VersaoSuportada = "1.0";
}

/// <summary>Linha agregada lida do CMCE; não tem dado de paciente (D10).</summary>
public sealed record MovimentoCmce(Guid ItemId, string Unidade, string Geres, DateOnly Competencia, int ListaTotal,
    int Oferta, int Ocupacao, int Demanda, int Fila, int Faltas, int Realizados, int Entradas, int Saidas);

/// <summary>Parâmetros configuráveis (AD08, RNF08), lidos da seção "Parametros" do appsettings.json.</summary>
public sealed class Parametros
{
    public decimal FaixaVerdeAte { get; init; }
    public decimal FaixaAmarelaAte { get; init; }
    public decimal FaixaLaranjaAte { get; init; }
    public decimal OcupacaoMinimaPadrao { get; init; }
    public decimal CoberturaMaximaPadrao { get; init; }
    public decimal OcupacaoMinimaPermitidaDe { get; init; }
    public decimal OcupacaoMinimaPermitidaAte { get; init; }
    public decimal CoberturaMaximaPermitidaDe { get; init; }
    public decimal CoberturaMaximaPermitidaAte { get; init; }
    public double LimiteDesatualizacaoHoras { get; init; }
    public double PrazoFaltaAutomaticaHoras { get; init; }
    public double PrazoCorrecaoFaltaDias { get; init; }
    public int[] OutboxIntervalosMinutos { get; init; } = [];
    public int MesesHistorico { get; init; }
    public string FusoHorario { get; init; } = "";
    /// <summary>P-C02: hora local a partir da qual a carga diária roda (madrugada).</summary>
    public int HoraCarga { get; init; }
    /// <summary>UC09 E1: intervalo entre tentativas automáticas quando o CMCE está indisponível.</summary>
    public int CargaNovaTentativaMinutos { get; init; }
    /// <summary>UC32 passo 2: orientações impressas no comprovante.</summary>
    public string OrientacoesComprovante { get; init; } = "";

    public void Validar()
    {
        if (FaixaVerdeAte <= 0 || FaixaAmarelaAte <= FaixaVerdeAte || FaixaLaranjaAte <= FaixaAmarelaAte ||
            OcupacaoMinimaPermitidaAte <= OcupacaoMinimaPermitidaDe || CoberturaMaximaPermitidaAte <= CoberturaMaximaPermitidaDe ||
            LimiteDesatualizacaoHoras <= 0 || PrazoFaltaAutomaticaHoras <= 0 || PrazoCorrecaoFaltaDias <= 0 ||
            OutboxIntervalosMinutos.Length == 0 || MesesHistorico <= 0 || string.IsNullOrWhiteSpace(FusoHorario) ||
            HoraCarga is < 0 or > 23 || CargaNovaTentativaMinutos <= 0)
            throw new InvalidOperationException("Revise a seção Parametros do appsettings.json.");
    }
}

public sealed class ParametroService(Parametros valores)
{
    public Parametros Valores => valores;
    public FaixasRisco Faixas => new(valores.FaixaVerdeAte, valores.FaixaAmarelaAte, valores.FaixaLaranjaAte);
    public Limiares LimiaresPadrao => new(valores.OcupacaoMinimaPadrao, valores.CoberturaMaximaPadrao);
    public TimeSpan PrazoFaltaAutomatica => TimeSpan.FromHours(valores.PrazoFaltaAutomaticaHoras);
    public TimeSpan PrazoCorrecaoFalta => TimeSpan.FromDays(valores.PrazoCorrecaoFaltaDias);
    public TimeSpan LimiteDesatualizacao => TimeSpan.FromHours(valores.LimiteDesatualizacaoHoras);
    public TimeZoneInfo Fuso => TimeZoneInfo.FindSystemTimeZoneById(valores.FusoHorario);

    public DateOnly Competencia(DateTimeOffset instante)
    {
        var local = TimeZoneInfo.ConvertTime(instante, Fuso);
        return new DateOnly(local.Year, local.Month, 1);
    }

    /// <summary>Limiares vigentes gravados (UC06); sem registro usa os padrões aprovados (P-C03).</summary>
    public Limiares Vigentes(IRepositorio repo)
    {
        var lista = repo.Consultar<Limiar>().ToArray();
        return new(lista.FirstOrDefault(x => x.Nome == Limiar.OcupacaoMinima)?.Valor ?? valores.OcupacaoMinimaPadrao,
            lista.FirstOrDefault(x => x.Nome == Limiar.CoberturaMaxima)?.Valor ?? valores.CoberturaMaximaPadrao);
    }
}

public sealed record Sessao(string Login, Perfil Perfil, string? Territorio);
public sealed record SolicitacaoCmd(Guid PacienteId, Guid ItemId, int Prioridade, string Justificativa, string DadosClinicos,
    bool Rascunho = false, bool ConfirmarDuplicidade = false);
/// <summary>UC25–UC28: decisão; ao autorizar, o médico define a prioridade (UC26 passo 1) e pode deixar observação (A1).</summary>
public sealed record DecisaoCmd(Estado Destino, string? Motivo, int? Prioridade = null);
public sealed record MarcacaoCmd(Guid SolicitacaoId, Guid VagaId, string? Motivo);
public sealed record SolicitacaoDto(Guid Id, string Paciente, string Item, Guid ItemId, int Prioridade, Estado Estado,
    string Justificativa, string DadosClinicos, string? Motivo, string? Complemento = null);
public sealed record ComprovanteDto(Guid Id, string Paciente, string Item, string Unidade, DateTimeOffset Horario,
    SituacaoMarcacao Situacao, SituacaoSync? Sincronizacao = null, string? Endereco = null, string? Orientacoes = null);

public sealed class EscopoPolicy
{
    public void Exigir(Sessao sessao, params Perfil[] perfis)
    {
        if (!perfis.Contains(sessao.Perfil)) throw new UnauthorizedAccessException();
    }

    public void Municipio(Sessao sessao, string municipio)
    {
        if (sessao.Perfil == Perfil.OperadorSms && sessao.Territorio != municipio)
            throw new UnauthorizedAccessException();
    }

    /// <summary>RF16/D11: restringe os indicadores ao território do perfil (Geres ou unidade).</summary>
    public IQueryable<Indicador> Indicadores(Sessao sessao, IQueryable<Indicador> consulta) => sessao.Perfil switch
    {
        Perfil.GestorGeres => consulta.Where(x => x.Geres == sessao.Territorio),
        Perfil.OperadorUe => consulta.Where(x => x.Unidade == sessao.Territorio),
        Perfil.OperadorSms => throw new UnauthorizedAccessException(),
        _ => consulta
    };

    /// <summary>UC02 E2: filtro fora do escopo (outra Geres ou unidade) é bloqueado.</summary>
    public bool FiltroPermitido(Sessao sessao, string? geres, string? unidade) => sessao.Perfil switch
    {
        Perfil.GestorGeres => string.IsNullOrEmpty(geres) || geres == sessao.Territorio,
        Perfil.OperadorUe => string.IsNullOrEmpty(unidade) || unidade == sessao.Territorio,
        Perfil.OperadorSms => false,
        _ => true
    };

    /// <summary>UC21 A1: SMS vê só o município e o Gestor Geres só a sua região.</summary>
    public IQueryable<Cota> Cotas(Sessao sessao, IQueryable<Cota> consulta) => sessao.Perfil switch
    {
        Perfil.OperadorSms => consulta.Where(x => x.Municipio == sessao.Territorio),
        Perfil.GestorGeres => consulta.Where(x => x.Geres == sessao.Territorio),
        Perfil.GestorGramb or Perfil.Administrador or Perfil.OperadorCentral => consulta,
        _ => throw new UnauthorizedAccessException()
    };
}

public sealed class AuditoriaService(IRepositorio repo, TimeProvider relogio)
{
    public void Registrar(string autor, string operacao, Guid alvo, string? anterior = null, string? novo = null)
        => repo.Adicionar(new Auditoria(Guid.NewGuid(), autor, operacao, alvo, relogio.GetUtcNow(), anterior, novo));
}

public sealed class AutenticacaoService(IRepositorio repo, AuditoriaService auditoria)
{
    public Task RegistrarLogin(Usuario usuario, CancellationToken ct)
    {
        auditoria.Registrar(usuario.Login, "Autenticar", usuario.Id);
        return repo.Salvar(ct);
    }

    public Usuario? Buscar(string login) => repo.Consultar<Usuario>().SingleOrDefault(x => x.Login == login);
}
