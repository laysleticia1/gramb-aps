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
public sealed class AvaliacaoController(AvaliacaoService avaliacao) : ControllerBase
{
    /// <summary>UC25: pendentes ordenadas por prioridade e tempo, com filtros por item e prioridade.</summary>
    [HttpGet]
    public Task<PendenteDto[]> Listar(Guid? item, int? prioridade, CancellationToken ct) =>
        avaliacao.Pendentes(User.ObterSessao(), item, prioridade, ct);

    /// <summary>UC25 A1: histórico do paciente.</summary>
    [HttpGet("{id:guid}/historico")]
    public Task<HistoricoPacienteDto> Historico(Guid id, CancellationToken ct) =>
        avaliacao.HistoricoPaciente(User.ObterSessao(), id, ct);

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
    public sealed record AtendimentoCmd(bool? Compareceu, string? Motivo);
    public sealed record CorrecaoCmd(string? Motivo);

    /// <summary>UC35 passo 1: marcações do dia da unidade.</summary>
    [HttpGet]
    public Task<AtendimentoDto[]> Listar(DateOnly? dia, CancellationToken ct) => atendimento.Listar(User.ObterSessao(), dia, ct);

    [HttpPost("{id:guid}")]
    public async Task<IActionResult> Registrar(Guid id, AtendimentoCmd cmd, CancellationToken ct)
    {
        if (cmd.Compareceu is not { } presente) return UnprocessableEntity(new { detail = "Informe se houve comparecimento." });
        if (cmd.Motivo?.Length > 500) return UnprocessableEntity(new { detail = "O motivo deve ter até 500 caracteres." });
        await atendimento.Registrar(User.ObterSessao(), id, presente, ct, cmd.Motivo);
        return NoContent();
    }

    /// <summary>UC35 A1: registro em lote ao fim do dia.</summary>
    [HttpPost("lote")]
    public async Task<IActionResult> RegistrarLote(RegistroAtendimentoCmd[] registros, CancellationToken ct)
    {
        if (registros.Any(x => x.Motivo?.Length > 500))
            return UnprocessableEntity(new { detail = "O motivo deve ter até 500 caracteres." });
        return Ok(new { registrados = await atendimento.RegistrarLote(User.ObterSessao(), registros, ct) });
    }

    /// <summary>UC36 A2 / P-C11: correção da falta automática pela unidade.</summary>
    [HttpPost("{id:guid}/corrigir")]
    public async Task<IActionResult> Corrigir(Guid id, CorrecaoCmd cmd, CancellationToken ct)
    {
        if (cmd.Motivo?.Length > 500) return UnprocessableEntity(new { detail = "O motivo deve ter até 500 caracteres." });
        await atendimento.CorrigirFalta(User.ObterSessao(), id, cmd.Motivo, ct);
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
    /// <summary>UC21: cota, uso e saldo com filtros de item, competência e território.</summary>
    [HttpGet]
    public CotasDto Listar([FromQuery] FiltroCota filtro) => cota.Listar(User.ObterSessao(), filtro);
}

/// <summary>UC01, UC02, UC03, UC05, UC11, UC12 e UC13 (Arquitetura 5.2): só leitura de Indicador.</summary>
[ApiController, Route("api/painel")]
public sealed class PainelController(PainelService painel) : ControllerBase
{
    [HttpGet]
    public Task<PainelDto> Consultar([FromQuery] FiltroPainel filtro, CancellationToken ct) =>
        painel.Consultar(User.ObterSessao(), filtro, ct);

    [HttpGet("opcoes")]
    public OpcoesPainelDto Opcoes() => painel.Opcoes(User.ObterSessao());

    [HttpGet("historico")]
    public Task<HistoricoDto> Historico([FromQuery] FiltroPainel filtro, CancellationToken ct) =>
        painel.Historico(User.ObterSessao(), filtro, ct);

    [HttpGet("medias-fila")]
    public Task<MediasFilaDto> MediasFila([FromQuery] FiltroPainel filtro, CancellationToken ct) =>
        painel.MediasFila(User.ObterSessao(), filtro, ct);

    [HttpGet("oferta-territorial")]
    public Task<OfertaTerritorialDto> OfertaTerritorial([FromQuery] FiltroPainel filtro, CancellationToken ct) =>
        painel.OfertaTerritorial(User.ObterSessao(), filtro, ct);

    [HttpGet("perdas")]
    public Task<PerdasDto> Perdas([FromQuery] FiltroPainel filtro, CancellationToken ct) =>
        painel.Perdas(User.ObterSessao(), filtro, ct);
}

/// <summary>UC04: score de risco e diagnóstico assistencial.</summary>
[ApiController, Route("api/diagnostico")]
public sealed class DiagnosticoController(DiagnosticoService diagnostico) : ControllerBase
{
    [HttpGet]
    public Task<DiagnosticoDto> Consultar([FromQuery] FiltroPainel filtro, CancellationToken ct) =>
        diagnostico.Consultar(User.ObterSessao(), filtro, ct);
}

/// <summary>UC06: configurar limiares (Gestor GRAMB).</summary>
[ApiController, Route("api/limiares")]
public sealed class LimiarController(LimiarService limiares) : ControllerBase
{
    [HttpGet]
    public LimiaresDto Obter() => limiares.Obter(User.ObterSessao());

    [HttpPost]
    public Task<LimiaresDto> Atualizar(LimiaresCmd cmd, CancellationToken ct) => limiares.Atualizar(User.ObterSessao(), cmd, ct);
}

/// <summary>UC07: área de alertas das especialidades críticas.</summary>
[ApiController, Route("api/alertas")]
public sealed class AlertaController(AlertaService alertas) : ControllerBase
{
    [HttpGet]
    public AlertasDto Listar() => alertas.Listar(User.ObterSessao());

    [HttpPost("{id:guid}/abrir")]
    public Task<AlertaDto> Abrir(Guid id, CancellationToken ct) => alertas.Abrir(User.ObterSessao(), id, ct);
}

/// <summary>UC08: exportar o painel filtrado em PDF ou planilha, só com dados agregados (AD11, RNF04).</summary>
[ApiController, Route("api/exportacao")]
public sealed class ExportacaoController(ExportacaoService exportacao) : ControllerBase
{
    [HttpGet("formatos")]
    public string[] Formatos() => exportacao.Formatos;

    [HttpGet]
    public async Task<IActionResult> Exportar([FromQuery] FiltroPainel filtro, string formato, CancellationToken ct)
    {
        var arquivo = await exportacao.Exportar(User.ObterSessao(), filtro, formato, ct);
        return File(arquivo.Conteudo, arquivo.TipoConteudo, arquivo.Nome);
    }
}
