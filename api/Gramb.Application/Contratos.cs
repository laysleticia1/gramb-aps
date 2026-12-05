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
    Task Enviar(OutboxSync evento, CancellationToken ct);
}

public sealed record Sessao(string Login, Perfil Perfil, string? Territorio);
public sealed record SolicitacaoCmd(Guid PacienteId, Guid ItemId, int Prioridade, string Justificativa, string DadosClinicos,
    bool Rascunho = false, bool ConfirmarDuplicidade = false);
public sealed record DecisaoCmd(Estado Destino, string? Motivo);
public sealed record MarcacaoCmd(Guid SolicitacaoId, Guid VagaId, string? Motivo);
public sealed record SolicitacaoDto(Guid Id, string Paciente, string Item, Guid ItemId, int Prioridade, Estado Estado,
    string Justificativa, string DadosClinicos, string? Motivo);
public sealed record ComprovanteDto(Guid Id, string Paciente, string Item, string Unidade, DateTimeOffset Horario, SituacaoMarcacao Situacao);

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
}

public sealed class AuditoriaService(IRepositorio repo, TimeProvider relogio)
{
    public void Registrar(string autor, string operacao, Guid alvo, string? anterior = null)
        => repo.Adicionar(new Auditoria(Guid.NewGuid(), autor, operacao, alvo, relogio.GetUtcNow(), anterior));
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
