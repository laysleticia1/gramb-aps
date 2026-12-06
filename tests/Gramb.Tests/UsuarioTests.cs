using Gramb.Application;
using Gramb.Domain;
using Xunit;

namespace Gramb.Tests;

internal sealed class HashFalso : IHashSenha
{
    public string Gerar(Usuario usuario, string senha) => "hash:" + senha.Length;
}

/// <summary>UC10: cadastro, edição e inativação de usuários com perfil e vínculo (RF16, RF17, RNF11).</summary>
public sealed class UsuarioTests
{
    private static readonly Sessao Admin = new("admin", Perfil.Administrador, null);

    private static (UsuarioService Servico, RepositorioMemoria Repo) Cenario()
    {
        var repo = new RepositorioMemoria();
        repo.Adicionar(new Usuario(Guid.NewGuid(), "admin", "x", Perfil.Administrador, null));
        return (new UsuarioService(repo, new EscopoPolicy(), new AuditoriaService(repo, TimeProvider.System), new HashFalso()), repo);
    }

    [Fact]
    public async Task CadastraComVinculoEAuditoria()
    {
        var (servico, repo) = Cenario();
        var dto = await servico.Cadastrar(Admin, new("Nova.Sms", "Operadora Fictícia", Perfil.OperadorSms,
            ReferenciaDemo.Municipio, "senha-ficticia-123"), default);
        Assert.Equal("nova.sms", dto.Login);
        Assert.True(dto.Ativo);
        Assert.Equal("hash:18", repo.Consultar<Usuario>().Single(x => x.Login == "nova.sms").SenhaHash);
        Assert.Contains(repo.Consultar<Auditoria>(), a => a.Operacao == "Cadastrar usuário" && a.Novo!.Contains("OperadorSms"));
    }

    [Fact] // UC10 E1
    public async Task LoginDuplicadoSenhaCurtaEVinculoInvalidoSaoRecusados()
    {
        var (servico, _) = Cenario();
        await Assert.ThrowsAsync<RegraException>(() => servico.Cadastrar(Admin,
            new("admin", "Outro", Perfil.GestorGramb, null, "senha-ficticia-123"), default));
        await Assert.ThrowsAsync<RegraException>(() => servico.Cadastrar(Admin,
            new("curta", "Curta", Perfil.GestorGramb, null, "123"), default));
        await Assert.ThrowsAsync<RegraException>(() => servico.Cadastrar(Admin,
            new("geres2", "Gestor", Perfil.GestorGeres, "Geres Inexistente", "senha-ficticia-123"), default));
        await Assert.ThrowsAsync<RegraException>(() => servico.Cadastrar(Admin,
            new("semvinculo", "Unidade", Perfil.OperadorUe, null, "senha-ficticia-123"), default));
    }

    [Fact] // UC10 A2 (P-C09): perfil estadual não guarda vínculo
    public async Task PerfilEstadualIgnoraVinculo()
    {
        var (servico, _) = Cenario();
        var dto = await servico.Cadastrar(Admin, new("central2", "Central", Perfil.OperadorCentral,
            ReferenciaDemo.Municipio, "senha-ficticia-123"), default);
        Assert.Null(dto.Territorio);
    }

    [Fact] // UC10 A1: inativa e reativa; não pode inativar a própria conta nem ser usado por outro perfil
    public async Task InativacaoEPermissoes()
    {
        var (servico, repo) = Cenario();
        var dto = await servico.Cadastrar(Admin, new("medico2", "Médico Fictício", Perfil.MedicoRegulador, null,
            "senha-ficticia-123"), default);
        Assert.False((await servico.AlterarSituacao(Admin, dto.Id, false, default)).Ativo);
        await Assert.ThrowsAsync<RegraException>(() => servico.AlterarSituacao(Admin, dto.Id, false, default));
        Assert.True((await servico.AlterarSituacao(Admin, dto.Id, true, default)).Ativo);

        var proprio = repo.Consultar<Usuario>().Single(x => x.Login == "admin").Id;
        await Assert.ThrowsAsync<RegraException>(() => servico.AlterarSituacao(Admin, proprio, false, default));
        Assert.Throws<UnauthorizedAccessException>(() => servico.Listar(new Sessao("gestor", Perfil.GestorGramb, null)));
    }

    [Fact]
    public async Task EdicaoRegistraAntesEDepois()
    {
        var (servico, repo) = Cenario();
        var dto = await servico.Cadastrar(Admin, new("ue2", "Unidade", Perfil.OperadorUe, ReferenciaDemo.Unidade,
            "senha-ficticia-123"), default);
        var editado = await servico.Editar(Admin, dto.Id, new(null, "Unidade II", Perfil.OperadorUe, ReferenciaDemo.UnidadeII, null), default);
        Assert.Equal(ReferenciaDemo.UnidadeII, editado.Territorio);
        var registro = repo.Consultar<Auditoria>().Single(a => a.Operacao == "Editar usuário");
        Assert.Contains(ReferenciaDemo.Unidade, registro.Anterior);
        Assert.Contains(ReferenciaDemo.UnidadeII, registro.Novo);
    }
}
