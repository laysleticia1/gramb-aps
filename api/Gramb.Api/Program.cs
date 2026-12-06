using System.Text;
using System.Text.Json.Serialization;
using FluentValidation;
using Gramb.Api;
using Gramb.Application;
using Gramb.Domain;
using Gramb.Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);
var connection = builder.Configuration.GetConnectionString("Gramb")
    ?? throw new InvalidOperationException("Configure ConnectionStrings__Gramb.");
var chave = builder.Configuration["GRAMB_JWT_KEY"];
if (string.IsNullOrWhiteSpace(chave) || Encoding.UTF8.GetByteCount(chave) < 32)
    throw new InvalidOperationException("Configure GRAMB_JWT_KEY com pelo menos 32 bytes.");
var senha = builder.Configuration["GRAMB_DEMO_PASSWORD"];
if (string.IsNullOrWhiteSpace(senha) || senha.Length < 12)
    throw new InvalidOperationException("Configure GRAMB_DEMO_PASSWORD com pelo menos 12 caracteres.");
var sessao = new SessaoToken(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(chave)),
    builder.Environment.IsDevelopment());
var parametros = builder.Configuration.GetSection("Parametros").Get<Parametros>()
    ?? throw new InvalidOperationException("Configure a seção Parametros no appsettings.json.");
parametros.Validar();
builder.Services.AddSingleton(parametros);
builder.Services.AddSingleton<ParametroService>();
builder.Services.AddSingleton(sessao);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IPasswordHasher<Usuario>, PasswordHasher<Usuario>>();
builder.Services.AddControllers().AddJsonOptions(o =>
    o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));
builder.Services.AddDbContext<GrambDb>(o => o.UseNpgsql(connection));
builder.Services.AddScoped<IRepositorio>(p => p.GetRequiredService<GrambDb>());
builder.Services.AddScoped<EscopoPolicy>();
builder.Services.AddScoped<AuditoriaService>();
builder.Services.AddScoped<AutenticacaoService>();
builder.Services.AddScoped<UsuarioService>();
builder.Services.AddScoped<IntegracaoService>();
builder.Services.AddScoped<NotificacaoService>();
builder.Services.AddSingleton<IHashSenha, HashSenha>();
builder.Services.AddScoped<SolicitacaoService>();
builder.Services.AddScoped<AvaliacaoService>();
builder.Services.AddScoped<FilaService>();
builder.Services.AddScoped<MarcacaoService>();
builder.Services.AddScoped<ComprovanteService>();
builder.Services.AddScoped<AtendimentoService>();
builder.Services.AddScoped<AgendaService>();
builder.Services.AddScoped<CotaService>();
builder.Services.AddScoped<PainelService>();
builder.Services.AddScoped<DiagnosticoService>();
builder.Services.AddScoped<LimiarService>();
builder.Services.AddScoped<AlertaService>();
builder.Services.AddScoped<ExportacaoService>();
builder.Services.AddSingleton<IExportador, ExportadorPdf>();
builder.Services.AddSingleton<IExportador, ExportadorPlanilha>();
builder.Services.AddScoped<CargaCmceService>();
builder.Services.AddScoped<IValidator<SolicitacaoCmd>, SolicitacaoValidator>();
builder.Services.AddScoped<IValidator<MarcacaoCmd>, MarcacaoValidator>();
builder.Services.AddSingleton<ICmceClient>(new CmceSimulado(builder.Configuration.GetValue<bool>("Cmce:FalharEnvio"),
    builder.Configuration.GetValue<bool>("Cmce:FalharCarga"), builder.Configuration.GetValue<bool>("Cmce:RegistrosInvalidos")));
builder.Services.AddSingleton<ICmceGateway, CmceGateway>();
builder.Services.AddHostedService<AgendadorJobs>();
builder.Services.AddAuthorization(o => o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidIssuer = SessaoToken.Emissor,
        ValidAudience = SessaoToken.Emissor,
        IssuerSigningKey = sessao.Chave,
        ValidateIssuerSigningKey = true,
        ClockSkew = TimeSpan.Zero
    };
    o.Events = new JwtBearerEvents
    {
        OnMessageReceived = contexto =>
        {
            contexto.Token = contexto.Request.Cookies[SessaoToken.Cookie];
            if (string.IsNullOrEmpty(contexto.Token)) contexto.NoResult();
            return Task.CompletedTask;
        },
        OnTokenValidated = async contexto =>
        {
            // UC10 A1 / UC14 E2: conta inativada perde o acesso já na próxima requisição [validar V15].
            // Se o Administrador mudou perfil ou vínculo, a sessão antiga deixa de valer e pede novo login.
            var login = contexto.Principal?.Identity?.Name;
            var repo = contexto.HttpContext.RequestServices.GetRequiredService<IRepositorio>();
            var atual = login is null ? null : await repo.Consultar<Usuario>().Where(x => x.Login == login)
                .Select(x => new { x.Ativo, x.Perfil, x.Territorio }).SingleOrDefaultAsync();
            if (atual is null || !atual.Ativo ||
                atual.Perfil.ToString() != contexto.Principal!.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value ||
                atual.Territorio != contexto.Principal.FindFirst("territorio")?.Value)
            {
                contexto.Fail("Conta inativa ou alterada.");
                return;
            }
            if (contexto.Principal is { } principal && contexto.Request.Path != "/api/autenticacao/sair")
                contexto.Response.OnStarting(() =>
                {
                    if (contexto.Response.StatusCode < 400 && contexto.Request.Path != "/api/autenticacao/entrar")
                        sessao.Emitir(contexto.Response, principal.Identity!.Name!,
                            principal.FindFirst(System.Security.Claims.ClaimTypes.Role)!.Value,
                            principal.FindFirst("territorio")?.Value);
                    return Task.CompletedTask;
                });
        }
    };
});

var app = builder.Build();
app.Use(async (contexto, next) =>
{
    contexto.Response.Headers.CacheControl = "no-store";
    if (!HttpMethods.IsGet(contexto.Request.Method) && !HttpMethods.IsHead(contexto.Request.Method) &&
        contexto.Request.Headers["X-Gramb-Request"] != "1")
    {
        await Results.Problem("Cabeçalho da aplicação ausente.", statusCode: 403).ExecuteAsync(contexto);
        return;
    }

    try { await next(contexto); }
    catch (RegraException ex) { await Results.Problem(ex.Message, statusCode: 422).ExecuteAsync(contexto); }
    catch (UnauthorizedAccessException)
    {
        await Results.Problem("Acesso fora do seu perfil ou território.", statusCode: 403).ExecuteAsync(contexto);
    }
    catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
    {
        await Results.Problem("Operação concorrente. Atualize a página e tente novamente.", statusCode: 409).ExecuteAsync(contexto);
    }
});
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<GrambDb>();
    await db.Database.MigrateAsync();
    var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<Usuario>>();
    var contas = new (string Login, Perfil Perfil, string? Territorio)[]
    {
        ("sms", Perfil.OperadorSms, ReferenciaDemo.Municipio),
        ("medico", Perfil.MedicoRegulador, null),
        ("gestor", Perfil.GestorGramb, null),
        ("geres", Perfil.GestorGeres, ReferenciaDemo.Geres),
        ("central", Perfil.OperadorCentral, null),
        ("unidade", Perfil.OperadorUe, ReferenciaDemo.Unidade),
        ("admin", Perfil.Administrador, null)
    };
    foreach (var conta in contas)
    {
        if (db.Consultar<Usuario>().Any(x => x.Login == conta.Login)) continue;
        var usuario = new Usuario(Guid.NewGuid(), conta.Login, "", conta.Perfil, conta.Territorio);
        usuario.TrocarSenha(hasher.HashPassword(usuario, senha));
        db.Adicionar(usuario);
    }

    // UC06 A2 / P-C03: limiares aprovados (70% e 1,30) gravados na primeira execução.
    foreach (var (nome, valor) in new[] { (Limiar.OcupacaoMinima, parametros.OcupacaoMinimaPadrao),
                 (Limiar.CoberturaMaxima, parametros.CoberturaMaximaPadrao) })
        if (!db.Consultar<Limiar>().Any(x => x.Nome == nome))
            db.Adicionar(new Limiar(Guid.NewGuid(), nome, valor));

    if (!db.Consultar<Paciente>().Any())
        for (var i = 1; i <= 6; i++)
            db.Adicionar(new Paciente(Guid.NewGuid(), $"DEMO-{i:000}", $"Paciente Fictício {i:00}", ReferenciaDemo.Municipio));
    await db.Salvar(CancellationToken.None);

    // UC23: pacientes de demonstração ganham CNS fictício (prefixo 000) para a busca por documento.
    foreach (var paciente in db.Consultar<Paciente>().Where(x => x.Cns == null && x.Cpf == null && x.Codigo.StartsWith("DEMO-")).ToList())
        paciente.DefinirDocumentos("000" + paciente.Codigo[5..].PadLeft(12, '0'), null);
    await db.Salvar(CancellationToken.None);
}
await app.RunAsync();
