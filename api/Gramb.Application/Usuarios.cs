using Gramb.Domain;

namespace Gramb.Application;

/// <summary>Hash de senha implementado na camada Api (ASP.NET Identity); a Application só conhece a interface.</summary>
public interface IHashSenha
{
    string Gerar(Usuario usuario, string senha);
}

public sealed record UsuarioDto(Guid Id, string Login, string Nome, Perfil Perfil, string? Territorio, bool Ativo);
public sealed record UsuarioCmd(string? Login, string? Nome, Perfil? Perfil, string? Territorio, string? Senha);
public sealed record OpcoesUsuarioDto(Perfil[] Perfis, Perfil[] Estaduais, string[] Geres, string[] Municipios, string[] Unidades);

/// <summary>UC10: o Administrador cadastra, edita, inativa e reativa usuários, com perfil e vínculo (RF16, RF17, RNF11).</summary>
public sealed class UsuarioService(IRepositorio repo, EscopoPolicy escopo, AuditoriaService auditoria, IHashSenha hash)
{
    public const int SenhaMinima = 12;

    public UsuarioDto[] Listar(Sessao sessao)
    {
        escopo.Exigir(sessao, Perfil.Administrador);
        return repo.Consultar<Usuario>().OrderBy(x => x.Login).ToArray().Select(Dto).ToArray();
    }

    /// <summary>UC10 passo 4: perfis e territórios conhecidos (referências textuais do protótipo, V01).</summary>
    public OpcoesUsuarioDto Opcoes(Sessao sessao)
    {
        escopo.Exigir(sessao, Perfil.Administrador);
        var (geres, municipios, unidades) = Territorios();
        return new(Enum.GetValues<Perfil>(), Enum.GetValues<Perfil>().Where(Usuario.Estadual).ToArray(), geres, municipios, unidades);
    }

    public async Task<UsuarioDto> Cadastrar(Sessao sessao, UsuarioCmd cmd, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.Administrador);
        var login = cmd.Login?.Trim().ToLowerInvariant() ?? "";
        if (login.Length is < 3 or > 40 || !login.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-'))
            throw new RegraException("O login deve ter de 3 a 40 caracteres: letras, números, ponto, hífen ou sublinhado.");
        if (repo.Consultar<Usuario>().Any(x => x.Login == login))
            throw new RegraException("Já existe um usuário com esse login."); // UC10 E1
        var perfil = cmd.Perfil ?? throw new RegraException("Selecione o perfil.");
        ValidarSenha(cmd.Senha, obrigatoria: true);
        ValidarTerritorio(perfil, cmd.Territorio);

        var usuario = new Usuario(Guid.NewGuid(), login, "", perfil, null);
        usuario.Definir(cmd.Nome ?? "", perfil, cmd.Territorio);
        usuario.TrocarSenha(hash.Gerar(usuario, cmd.Senha!));
        repo.Adicionar(usuario);
        auditoria.Registrar(sessao.Login, "Cadastrar usuário", usuario.Id, null, Descrever(usuario));
        await repo.Salvar(ct);
        return Dto(usuario);
    }

    public async Task<UsuarioDto> Editar(Sessao sessao, Guid id, UsuarioCmd cmd, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.Administrador);
        var usuario = Obter(id);
        var perfil = cmd.Perfil ?? usuario.Perfil;
        if (usuario.Login == sessao.Login && perfil != Perfil.Administrador)
            throw new RegraException("Você não pode retirar o seu próprio perfil de Administrador.");
        ValidarSenha(cmd.Senha, obrigatoria: false);
        ValidarTerritorio(perfil, cmd.Territorio);
        var anterior = Descrever(usuario);
        usuario.Definir(cmd.Nome ?? usuario.Nome, perfil, cmd.Territorio);
        if (!string.IsNullOrEmpty(cmd.Senha)) usuario.TrocarSenha(hash.Gerar(usuario, cmd.Senha));
        auditoria.Registrar(sessao.Login, "Editar usuário", id, anterior,
            Descrever(usuario) + (string.IsNullOrEmpty(cmd.Senha) ? "" : "; senha redefinida"));
        await repo.Salvar(ct);
        return Dto(usuario);
    }

    /// <summary>UC10 A1: inativação com confirmação na tela; o acesso fica bloqueado (UC14 E2).</summary>
    public async Task<UsuarioDto> AlterarSituacao(Sessao sessao, Guid id, bool ativo, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.Administrador);
        var usuario = Obter(id);
        if (!ativo && usuario.Login == sessao.Login) throw new RegraException("Você não pode inativar a sua própria conta.");
        if (ativo) usuario.Reativar(); else usuario.Inativar();
        auditoria.Registrar(sessao.Login, ativo ? "Reativar usuário" : "Inativar usuário", id,
            ativo ? "inativo" : "ativo", ativo ? "ativo" : "inativo");
        await repo.Salvar(ct);
        return Dto(usuario);
    }

    private Usuario Obter(Guid id) => repo.Consultar<Usuario>().SingleOrDefault(x => x.Id == id)
        ?? throw new RegraException("Usuário não encontrado.");

    private static void ValidarSenha(string? senha, bool obrigatoria)
    {
        if (string.IsNullOrEmpty(senha) && !obrigatoria) return;
        if (string.IsNullOrEmpty(senha) || senha.Length < SenhaMinima || senha.Length > 256)
            throw new RegraException($"A senha inicial deve ter de {SenhaMinima} a 256 caracteres.");
    }

    /// <summary>RF16/D11: o vínculo precisa ser um território conhecido e coerente com o perfil.</summary>
    private void ValidarTerritorio(Perfil perfil, string? territorio)
    {
        if (Usuario.Estadual(perfil) || string.IsNullOrWhiteSpace(territorio)) return;
        var (geres, municipios, unidades) = Territorios();
        var validos = perfil switch
        {
            Perfil.GestorGeres => geres,
            Perfil.OperadorSms => municipios,
            Perfil.OperadorUe => unidades,
            _ => []
        };
        if (!validos.Contains(territorio.Trim()))
            throw new RegraException(perfil switch
            {
                Perfil.GestorGeres => "Selecione uma Geres cadastrada.",
                Perfil.OperadorSms => "Selecione um município cadastrado.",
                _ => "Selecione uma unidade executante cadastrada."
            });
    }

    private (string[] Geres, string[] Municipios, string[] Unidades) Territorios()
    {
        // Materializa antes do Append: o EF Core não traduz Append para SQL.
        var geres = repo.Consultar<Agenda>().Select(x => x.Geres).Concat(repo.Consultar<Indicador>().Select(x => x.Geres))
            .ToArray().Append(ReferenciaDemo.Geres).Append(ReferenciaDemo.GeresII).Distinct().Order().ToArray();
        var municipios = repo.Consultar<Cota>().Where(x => x.Municipio != null).Select(x => x.Municipio!)
            .Concat(repo.Consultar<Paciente>().Select(x => x.Municipio)).ToArray()
            .Concat(ReferenciaDemo.MunicipiosPorGeres.Values.SelectMany(x => x)).Distinct().Order().ToArray();
        var unidades = repo.Consultar<Agenda>().Select(x => x.Unidade).Concat(repo.Consultar<Indicador>().Select(x => x.Unidade))
            .ToArray().Append(ReferenciaDemo.Unidade).Append(ReferenciaDemo.UnidadeII).Distinct().Order().ToArray();
        return (geres, municipios, unidades);
    }

    private static string Descrever(Usuario x) => $"nome {x.Nome}; perfil {x.Perfil}; vínculo {x.Territorio ?? "estadual"}";
    private static UsuarioDto Dto(Usuario x) => new(x.Id, x.Login, x.Nome, x.Perfil, x.Territorio, x.Ativo);
}
