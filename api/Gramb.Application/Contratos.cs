using Gramb.Domain;

namespace Gramb.Application;

public interface IRepositorio
{
    IQueryable<T> Consultar<T>() where T : class;
    void Adicionar<T>(T entidade) where T : class;
    Task Salvar(CancellationToken ct = default);
}

public interface ICmceGateway
{
    IReadOnlyList<ItemAgendamento> LerItens();
    /// <summary>Movimento mensal agregado do CMCE (oferta, ocupação, demanda, fila...) por item e unidade (UC09, AD09).</summary>
    IReadOnlyList<MovimentoCmce> LerMovimentos(DateOnly competenciaAtual, int meses);
    Task Enviar(OutboxSync evento, CancellationToken ct);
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

    public void Validar()
    {
        if (FaixaVerdeAte <= 0 || FaixaAmarelaAte <= FaixaVerdeAte || FaixaLaranjaAte <= FaixaAmarelaAte ||
            OcupacaoMinimaPermitidaAte <= OcupacaoMinimaPermitidaDe || CoberturaMaximaPermitidaAte <= CoberturaMaximaPermitidaDe ||
            LimiteDesatualizacaoHoras <= 0 || PrazoFaltaAutomaticaHoras <= 0 || PrazoCorrecaoFaltaDias <= 0 ||
            OutboxIntervalosMinutos.Length == 0 || MesesHistorico <= 0 || string.IsNullOrWhiteSpace(FusoHorario))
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
public sealed record DecisaoCmd(Estado Destino, string? Motivo);
public sealed record MarcacaoCmd(Guid SolicitacaoId, Guid VagaId, string? Motivo);
public sealed record SolicitacaoDto(Guid Id, string Paciente, string Item, Guid ItemId, int Prioridade, Estado Estado,
    string Justificativa, string DadosClinicos, string? Motivo);
public sealed record ComprovanteDto(Guid Id, string Paciente, string Item, string Unidade, DateTimeOffset Horario,
    SituacaoMarcacao Situacao, SituacaoSync? Sincronizacao = null);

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
