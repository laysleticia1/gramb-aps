using Gramb.Domain;

namespace Gramb.Application;

public sealed record NotificacaoDto(Guid Id, string Titulo, string Mensagem, DateTimeOffset CriadaEm, DateTimeOffset? LidaEm);

/// <summary>NotificacaoService (Arquitetura 5.1): avisos só dentro do sistema, sem e-mail nem SMS (AD12).</summary>
public sealed class NotificacaoService(IRepositorio repo, TimeProvider relogio)
{
    /// <summary>Grava o aviso na mesma transação da operação que o originou (quem chama salva).</summary>
    public void Notificar(Perfil destino, string? territorio, string titulo, string mensagem) =>
        repo.Adicionar(new Notificacao(Guid.NewGuid(), destino, territorio, titulo, mensagem, relogio.GetUtcNow()));

    public NotificacaoDto[] Listar(Sessao sessao) => Minhas(sessao).OrderByDescending(x => x.CriadaEm).Take(100).ToArray()
        .Select(x => new NotificacaoDto(x.Id, x.Titulo, x.Mensagem, x.CriadaEm, x.LidaEm)).ToArray();

    public int NaoLidas(Sessao sessao) => Minhas(sessao).Count(x => x.LidaEm == null);

    public async Task Ler(Sessao sessao, Guid id, CancellationToken ct)
    {
        var aviso = Minhas(sessao).SingleOrDefault(x => x.Id == id) ?? throw new RegraException("Aviso indisponível.");
        aviso.Ler(sessao.Login, relogio.GetUtcNow());
        await repo.Salvar(ct);
    }

    private IQueryable<Notificacao> Minhas(Sessao sessao) => repo.Consultar<Notificacao>()
        .Where(x => x.Destino == sessao.Perfil && (x.Territorio == null || x.Territorio == sessao.Territorio));
}
