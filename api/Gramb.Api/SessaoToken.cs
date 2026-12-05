using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Gramb.Application;
using Gramb.Domain;
using Microsoft.IdentityModel.Tokens;

namespace Gramb.Api;

public sealed class SessaoToken(SymmetricSecurityKey chave, bool desenvolvimento)
{
    public const string Cookie = "gramb_sessao";
    public const string Emissor = "GRAMB";
    public SymmetricSecurityKey Chave => chave;

    public CookieOptions Opcoes() => new()
    {
        HttpOnly = true, Secure = !desenvolvimento,
        SameSite = SameSiteMode.Strict, Path = "/api"
    };

    public void Emitir(HttpResponse resposta, string login, string perfil, string? territorio)
    {
        var agora = DateTime.UtcNow;
        var claims = new List<Claim> { new(ClaimTypes.Name, login), new(ClaimTypes.Role, perfil) };
        if (territorio is not null) claims.Add(new Claim("territorio", territorio));
        var token = new JwtSecurityToken(Emissor, Emissor, claims, agora, agora.AddMinutes(30),
            new SigningCredentials(chave, SecurityAlgorithms.HmacSha256));
        var opcoes = Opcoes();
        opcoes.MaxAge = TimeSpan.FromMinutes(30);
        resposta.Cookies.Append(Cookie, new JwtSecurityTokenHandler().WriteToken(token), opcoes);
    }
}

public static class Requisicao
{
    public static Sessao ObterSessao(this ClaimsPrincipal principal) =>
        new(principal.Identity!.Name!, Enum.Parse<Perfil>(principal.FindFirstValue(ClaimTypes.Role)!),
            principal.FindFirstValue("territorio"));
}
