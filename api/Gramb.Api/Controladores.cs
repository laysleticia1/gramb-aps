using FluentValidation;
using Gramb.Application;
using Gramb.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace Gramb.Api;

[ApiController, Route("api/autenticacao")]
public sealed class AutenticacaoController(AutenticacaoService autenticacao, IPasswordHasher<Usuario> senhas,
    SessaoToken token) : ControllerBase
{
    public sealed record LoginCmd(string Login, string Senha);

    [AllowAnonymous, HttpPost("entrar")]
    public async Task<IActionResult> Entrar(LoginCmd cmd, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(cmd.Login) || string.IsNullOrEmpty(cmd.Senha) || cmd.Senha.Length > 256)
            return Unauthorized();
        var usuario = autenticacao.Buscar(cmd.Login.Trim().ToLowerInvariant());
        if (usuario is null || senhas.VerifyHashedPassword(usuario, usuario.SenhaHash, cmd.Senha) == PasswordVerificationResult.Failed)
            return Unauthorized();
        await autenticacao.RegistrarLogin(usuario, ct);
        token.Emitir(Response, usuario.Login, usuario.Perfil.ToString(), usuario.Territorio);
        return Ok(new Sessao(usuario.Login, usuario.Perfil, usuario.Territorio));
    }

    [HttpGet("sessao")]
    public Sessao SessaoAtual() => User.ObterSessao();

    [AllowAnonymous, HttpPost("sair")]
    public IActionResult Sair()
    {
        Response.Cookies.Delete(SessaoToken.Cookie, token.Opcoes());
        return NoContent();
    }
}

[ApiController, Route("api/solicitacoes")]
public sealed class SolicitacaoController(SolicitacaoService solicitacoes, IValidator<SolicitacaoCmd> validador) : ControllerBase
{
    public sealed record AjusteCmd(string? Justificativa, string? DadosClinicos, string? Cancelar);

    [HttpPost("{id:guid}/ajustar")]
    public async Task<IActionResult> Ajustar(Guid id, AjusteCmd cmd, CancellationToken ct)
    {
        if (cmd.Justificativa?.Length > 500 || cmd.DadosClinicos?.Length > 2000 || cmd.Cancelar?.Length > 500)
            return UnprocessableEntity(new { detail = "Justificativa ou motivo acima de 500 caracteres, ou dados acima de 2000." });
        await solicitacoes.Ajustar(User.ObterSessao(), id, cmd.Justificativa, cmd.DadosClinicos, cmd.Cancelar, ct);
        return NoContent();
    }

    [HttpGet("catalogo")]
    public object Catalogo() => solicitacoes.Catalogo(User.ObterSessao());

    [HttpGet]
    public Task<SolicitacaoDto[]> Listar(CancellationToken ct) => solicitacoes.Listar(User.ObterSessao(), false, ct);

    [HttpPost]
    public async Task<IActionResult> Criar(SolicitacaoCmd cmd, CancellationToken ct)
    {
        var validacao = await validador.ValidateAsync(cmd, ct);
        if (!validacao.IsValid) return UnprocessableEntity(new { detail = string.Join(" ", validacao.Errors.Select(x => x.ErrorMessage)) });
        return Ok(new { id = await solicitacoes.Criar(User.ObterSessao(), cmd, ct) });
    }
}

[ApiController, Route("api/avaliacoes")]
public sealed class AvaliacaoController(SolicitacaoService solicitacoes, AvaliacaoService avaliacao) : ControllerBase
{
    [HttpGet]
    public Task<SolicitacaoDto[]> Listar(CancellationToken ct) => solicitacoes.Listar(User.ObterSessao(), true, ct);

    [HttpPost("{id:guid}")]
    public async Task<IActionResult> Decidir(Guid id, DecisaoCmd cmd, CancellationToken ct)
    {
        if (cmd.Motivo?.Length > 500) return UnprocessableEntity(new { detail = "O motivo deve ter até 500 caracteres." });
        await avaliacao.Decidir(User.ObterSessao(), id, cmd, ct);
        return NoContent();
    }
}

[ApiController, Route("api/fila")]
public sealed class FilaController(FilaService fila) : ControllerBase
{
    [HttpGet]
    public EntradaFila[] Listar(Guid? item) => fila.Listar(User.ObterSessao(), item);
}

[ApiController, Route("api/marcacoes")]
public sealed class MarcacaoController(MarcacaoService marcacao, IValidator<MarcacaoCmd> validador) : ControllerBase
{
    public sealed record DesmarcacaoCmd(string? Motivo);

    [HttpPost]
    public async Task<IActionResult> Marcar(MarcacaoCmd cmd, CancellationToken ct)
    {
        var validacao = await validador.ValidateAsync(cmd, ct);
        if (!validacao.IsValid) return UnprocessableEntity(new { detail = string.Join(" ", validacao.Errors.Select(x => x.ErrorMessage)) });
        return Ok(await marcacao.Marcar(User.ObterSessao(), cmd, ct));
    }

    [HttpPost("{id:guid}/desmarcar")]
    public async Task<IActionResult> Desmarcar(Guid id, DesmarcacaoCmd cmd, CancellationToken ct)
    {
        if (cmd.Motivo?.Length > 500) return UnprocessableEntity(new { detail = "O motivo deve ter até 500 caracteres." });
        await marcacao.Desmarcar(User.ObterSessao(), id, cmd.Motivo, ct);
        return NoContent();
    }
}

[ApiController, Route("api/comprovantes")]
public sealed class ComprovanteController(ComprovanteService comprovante) : ControllerBase
{
    [HttpGet]
    public Task<ComprovanteDto[]> Listar(Guid? id, CancellationToken ct) => comprovante.Listar(User.ObterSessao(), id, ct);
}

[ApiController, Route("api/atendimentos")]
public sealed class AtendimentoController(AtendimentoService atendimento) : ControllerBase
{
    public sealed record AtendimentoCmd(bool? Compareceu);

    [HttpPost("{id:guid}")]
    public async Task<IActionResult> Registrar(Guid id, AtendimentoCmd cmd, CancellationToken ct)
    {
        if (cmd.Compareceu is not { } presente) return UnprocessableEntity(new { detail = "Informe se houve comparecimento." });
        await atendimento.Registrar(User.ObterSessao(), id, presente, ct);
        return NoContent();
    }
}

[ApiController, Route("api/agendas")]
public sealed class AgendaController(AgendaService agenda) : ControllerBase
{
    [HttpGet]
    public object Listar(bool apenasLivres) => agenda.Listar(apenasLivres);
}

[ApiController, Route("api/cotas")]
public sealed class CotaController(CotaService cota) : ControllerBase
{
    [HttpGet]
    public object Listar() => cota.Listar(User.ObterSessao());
}

[ApiController, Route("api/painel")]
public sealed class PainelController(PainelService painel, IConfiguration config) : ControllerBase
{
    [HttpGet]
    public object Consultar(Guid? item, string? unidade) =>
        painel.Consultar(User.ObterSessao(), item, unidade, config.GetValue("Painel:ValidadeHoras", 48.0));
}
