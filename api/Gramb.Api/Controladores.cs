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
        // UC14 E1/E2: credencial inválida ou conta inativa recebem a mesma mensagem genérica (RF17, RF21).
        if (usuario is null || !usuario.Ativo ||
            senhas.VerifyHashedPassword(usuario, usuario.SenhaHash, cmd.Senha) == PasswordVerificationResult.Failed)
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
    public sealed record AjusteCmd(string? Justificativa, string? DadosClinicos, string? Cancelar, string? Complemento = null,
        int? Prioridade = null);

    [HttpPost("{id:guid}/ajustar")]
    public async Task<IActionResult> Ajustar(Guid id, AjusteCmd cmd, CancellationToken ct)
    {
        if (cmd.Justificativa?.Length > 500 || cmd.DadosClinicos?.Length > 2000 || cmd.Cancelar?.Length > 500 ||
            cmd.Complemento?.Length > 2000)
            return UnprocessableEntity(new { detail = "Justificativa ou motivo acima de 500 caracteres, ou dados acima de 2000." });
        await solicitacoes.Ajustar(User.ObterSessao(), id, cmd.Justificativa, cmd.DadosClinicos, cmd.Cancelar, ct,
            cmd.Complemento, cmd.Prioridade);
        return NoContent();
    }

    /// <summary>UC23 passos 1 e 2: busca do paciente pelo CNS ou CPF fictício.</summary>
    [HttpGet("pacientes")]
    public async Task<IActionResult> BuscarPaciente(string? documento, CancellationToken ct) =>
        await solicitacoes.BuscarPaciente(User.ObterSessao(), documento, ct) is { } paciente ? Ok(paciente)
            : NotFound(new { detail = "Paciente não encontrado no seu município. Cadastre com os dados mínimos." });

    /// <summary>UC23 A1: cadastro mínimo do paciente.</summary>
    [HttpPost("pacientes")]
    public Task<PacienteDto> CadastrarPaciente(PacienteCmd cmd, CancellationToken ct) =>
        solicitacoes.CadastrarPaciente(User.ObterSessao(), cmd, ct);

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
    /// <summary>UC29: fila no escopo do perfil, com filtros e paginação; devolve DTO, não a entidade (Arquitetura 3.1).</summary>
    [HttpGet]
    public FilaDto Listar([FromQuery] FiltroFila filtro) => fila.Listar(User.ObterSessao(), filtro);

    /// <summary>UC29 A1: visão agregada para o gestor (D10).</summary>
    [HttpGet("resumo")]
    public ResumoFilaDto[] Resumo(Guid? item) => fila.Resumo(User.ObterSessao(), item);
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

/// <summary>UC15–UC18 (Arquitetura 5.2: AgendaController).</summary>
[ApiController, Route("api/agendas")]
public sealed class AgendaController(AgendaService agenda) : ControllerBase
{
    [HttpGet]
    public VagaDto[] Listar(bool apenasLivres) => agenda.Listar(apenasLivres);

    // UC15 e UC16 (Operador da UE)
    [HttpGet("unidade")]
    public AgendaDto[] DaUnidade() => agenda.DaUnidade(User.ObterSessao());

    [HttpGet("modelo")]
    public ElaboracaoDto Modelo(Guid item, DateOnly competencia) => agenda.Modelo(User.ObterSessao(), item, competencia);

    [HttpPost("elaboracao")]
    public Task<AgendaDto> Elaborar(ElaborarAgendaCmd cmd, CancellationToken ct) =>
        cmd.Horarios.Length > 500 ? throw new RegraException("Até 500 vagas por envio.") : agenda.Elaborar(User.ObterSessao(), cmd, ct);

    [HttpPost("{id:guid}/alteracoes")]
    public Task<ImpactoDto> Alterar(Guid id, AlterarAgendaCmd cmd, CancellationToken ct) =>
        cmd.Motivo?.Length > 500 ? throw new RegraException("O motivo deve ter até 500 caracteres.") : agenda.Alterar(User.ObterSessao(), id, cmd, ct);

    // UC17 e UC18 (Operador da Central)
    [HttpGet("enviadas")]
    public AgendaDto[] Enviadas() => agenda.Enviadas(User.ObterSessao());

    [HttpPost("{id:guid}/aceitar")]
    public Task<AgendaDto> Aceitar(Guid id, DecisaoAgendaCmd cmd, CancellationToken ct) => agenda.Aceitar(User.ObterSessao(), id, cmd, ct);

    [HttpPost("{id:guid}/devolver")]
    public Task<AgendaDto> Devolver(Guid id, DecisaoAgendaCmd cmd, CancellationToken ct) => agenda.Devolver(User.ObterSessao(), id, Limitar(cmd), ct);

    [HttpGet("alteracoes")]
    public Task<AlteracoesAgendaDto[]> AlteracoesPendentes(CancellationToken ct) => agenda.AlteracoesPendentes(User.ObterSessao(), ct);

    [HttpPost("{id:guid}/alteracoes/aprovar")]
    public Task<AfetadoDto[]> AprovarAlteracoes(Guid id, DecisaoAgendaCmd cmd, CancellationToken ct) =>
        agenda.AprovarAlteracoes(User.ObterSessao(), id, cmd, ct);

    [HttpPost("{id:guid}/alteracoes/devolver")]
    public async Task<IActionResult> DevolverAlteracoes(Guid id, DecisaoAgendaCmd cmd, CancellationToken ct)
    {
        await agenda.DevolverAlteracoes(User.ObterSessao(), id, Limitar(cmd), ct);
        return NoContent();
    }

    private static DecisaoAgendaCmd Limitar(DecisaoAgendaCmd cmd) =>
        cmd.Motivo?.Length > 500 ? throw new RegraException("O motivo deve ter até 500 caracteres.") : cmd;
}

/// <summary>UC34: realocação pela Central (MarcacaoController na Arquitetura 5.2).</summary>
[ApiController, Route("api/realocacoes")]
public sealed class RealocacaoController(MarcacaoService marcacao) : ControllerBase
{
    [HttpGet]
    public Task<RealocacaoPendenteDto[]> Afetados(CancellationToken ct) => marcacao.Afetados(User.ObterSessao(), ct);

    [HttpPost("{id:guid}")]
    public async Task<IActionResult> Realocar(Guid id, RealocarCmd cmd, CancellationToken ct) =>
        Ok(new { id = await marcacao.Realocar(User.ObterSessao(), id, cmd, ct) });

    [HttpPost("{id:guid}/fila")]
    public async Task<IActionResult> DevolverAFila(Guid id, DevolucaoFilaCmd cmd, CancellationToken ct)
    {
        if (cmd.Motivo?.Length > 500) return UnprocessableEntity(new { detail = "O motivo deve ter até 500 caracteres." });
        await marcacao.DevolverAfetadoAFila(User.ObterSessao(), id, cmd, ct);
        return NoContent();
    }
}

[ApiController, Route("api/cotas")]
public sealed class CotaController(CotaService cota) : ControllerBase
{
    /// <summary>UC21: cota, uso e saldo com filtros de item, competência e território.</summary>
    [HttpGet]
    public CotasDto Listar([FromQuery] FiltroCota filtro) => cota.Listar(User.ObterSessao(), filtro);

    /// <summary>UC19: liberação de cotas às Geres (Gestor GRAMB).</summary>
    [HttpGet("liberacao")]
    public LiberacaoDto Liberacao(Guid item, DateOnly competencia) => cota.Liberacao(User.ObterSessao(), item, competencia);

    [HttpPost("liberacao")]
    public Task<LiberacaoDto> Liberar(CotasCmd cmd, CancellationToken ct) => cota.Liberar(User.ObterSessao(), cmd, ct);

    /// <summary>UC20: distribuição da cota da Geres aos municípios (Gestor Geres).</summary>
    [HttpGet("distribuicao")]
    public DistribuicaoDto Distribuicao(Guid item, DateOnly competencia) => cota.Distribuicao(User.ObterSessao(), item, competencia);

    [HttpPost("distribuicao")]
    public Task<DistribuicaoDto> Distribuir(CotasCmd cmd, CancellationToken ct) => cota.Distribuir(User.ObterSessao(), cmd, ct);

    /// <summary>UC22: saldos disponíveis e remanejamento (Gestor GRAMB); sugestão do Gestor Geres (A1).</summary>
    [HttpGet("remanejamento")]
    public SaldoCotaDto[] Saldos(Guid item, DateOnly competencia) => cota.Saldos(User.ObterSessao(), item, competencia);

    [HttpPost("remanejamento")]
    public Task<SaldoCotaDto[]> Remanejar(RemanejamentoCmd cmd, CancellationToken ct) =>
        cota.Remanejar(User.ObterSessao(), Limitar(cmd), ct);

    [HttpPost("remanejamento/sugestao")]
    public async Task<IActionResult> Sugerir(RemanejamentoCmd cmd, CancellationToken ct)
    {
        await cota.Sugerir(User.ObterSessao(), Limitar(cmd), ct);
        return NoContent();
    }

    private static RemanejamentoCmd Limitar(RemanejamentoCmd cmd) =>
        cmd.Justificativa?.Length > 500 ? throw new RegraException("A justificativa deve ter até 500 caracteres.") : cmd;
}

/// <summary>Avisos dentro do sistema para o perfil e território da sessão (AD12).</summary>
[ApiController, Route("api/notificacoes")]
public sealed class NotificacaoController(NotificacaoService notificacoes) : ControllerBase
{
    [HttpGet]
    public NotificacaoDto[] Listar() => notificacoes.Listar(User.ObterSessao());

    [HttpGet("nao-lidas")]
    public int NaoLidas() => notificacoes.NaoLidas(User.ObterSessao());

    [HttpPost("{id:guid}/ler")]
    public async Task<IActionResult> Ler(Guid id, CancellationToken ct)
    {
        await notificacoes.Ler(User.ObterSessao(), id, ct);
        return NoContent();
    }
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

/// <summary>UC09: integração com o CMCE para o Administrador (histórico, inconsistências e reprocessos) [validar V08].</summary>
[ApiController, Route("api/integracao")]
public sealed class IntegracaoController(IntegracaoService integracao) : ControllerBase
{
    public sealed record ReprocessoOutboxCmd(Guid? Id);

    [HttpGet]
    public IntegracaoDto Consultar() => integracao.Consultar(User.ObterSessao());

    [HttpGet("cargas/{id:guid}/inconsistencias")]
    public InconsistenciaDto[] Inconsistencias(Guid id) => integracao.Inconsistencias(User.ObterSessao(), id);

    [HttpPost("cargas")]
    public Task<CargaDto> Reprocessar(CancellationToken ct) => integracao.Reprocessar(User.ObterSessao(), ct);

    [HttpPost("outbox")]
    public async Task<IActionResult> ReprocessarOutbox(ReprocessoOutboxCmd cmd, CancellationToken ct) =>
        Ok(new { reprocessados = await integracao.ReprocessarOutbox(User.ObterSessao(), cmd.Id, ct) });
}

/// <summary>UC10: gerenciar usuários e perfis (Administrador).</summary>
[ApiController, Route("api/usuarios")]
public sealed class UsuarioController(UsuarioService usuarios) : ControllerBase
{
    public sealed record SituacaoCmd(bool Ativo);

    [HttpGet]
    public UsuarioDto[] Listar() => usuarios.Listar(User.ObterSessao());

    [HttpGet("opcoes")]
    public OpcoesUsuarioDto Opcoes() => usuarios.Opcoes(User.ObterSessao());

    [HttpPost]
    public Task<UsuarioDto> Cadastrar(UsuarioCmd cmd, CancellationToken ct) => usuarios.Cadastrar(User.ObterSessao(), Limitar(cmd), ct);

    [HttpPost("{id:guid}")]
    public Task<UsuarioDto> Editar(Guid id, UsuarioCmd cmd, CancellationToken ct) => usuarios.Editar(User.ObterSessao(), id, Limitar(cmd), ct);

    [HttpPost("{id:guid}/situacao")]
    public Task<UsuarioDto> AlterarSituacao(Guid id, SituacaoCmd cmd, CancellationToken ct) =>
        usuarios.AlterarSituacao(User.ObterSessao(), id, cmd.Ativo, ct);

    private static UsuarioCmd Limitar(UsuarioCmd cmd) => cmd.Nome?.Length > 120 || cmd.Territorio?.Length > 120
        ? throw new RegraException("Nome e vínculo devem ter até 120 caracteres.") : cmd;
}

/// <summary>Adaptador do IHashSenha sobre o PasswordHasher do ASP.NET Identity (RNF03: senha com hash).</summary>
public sealed class HashSenha(IPasswordHasher<Usuario> senhas) : IHashSenha
{
    public string Gerar(Usuario usuario, string senha) => senhas.HashPassword(usuario, senha);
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
