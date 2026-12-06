using Gramb.Domain;

namespace Gramb.Application;

public sealed record CargaDto(Guid Id, DateTimeOffset Inicio, DateTimeOffset? Fim, ResultadoCarga Resultado, int Volume,
    int Rejeitados, string? Causa, string Autor, bool Manual);
public sealed record InconsistenciaDto(string Registro, string Campo, string Descricao);
public sealed record EventoOutboxDto(Guid Id, Guid AlvoId, string Operacao, DateTimeOffset Inicial, DateTimeOffset Proxima,
    int Falhas, SituacaoSync Situacao, string? UltimoErro);
public sealed record IntegracaoDto(DateTimeOffset? UltimaCargaValida, bool Desatualizado, CargaDto? UltimaTentativa,
    CargaDto[] Cargas, EventoOutboxDto[] Pendencias, int OutboxPendentes, int OutboxFalhos);

/// <summary>
/// UC09 (integração com o CMCE) para o Administrador: histórico de cargas e falhas (RF23), relatório de inconsistências
/// (P-C09), reprocessamento manual da carga (A1, P-C02) e do Outbox (Arquitetura R02). Tela fora da Arquitetura 5.2 [validar V08].
/// </summary>
public sealed class IntegracaoService(IRepositorio repo, EscopoPolicy escopo, AuditoriaService auditoria,
    CargaCmceService carga, PainelService painel, TimeProvider relogio)
{
    public IntegracaoDto Consultar(Sessao sessao)
    {
        escopo.Exigir(sessao, Perfil.Administrador);
        var cargas = repo.Consultar<Carga>().OrderByDescending(x => x.Instante).Take(30).ToArray().Select(Dto).ToArray();
        var ultimaValida = painel.UltimaCarga();
        var outbox = repo.Consultar<OutboxSync>().Where(x => x.Situacao != SituacaoSync.Enviado)
            .OrderByDescending(x => x.Inicial).Take(100).ToArray()
            .Select(x => new EventoOutboxDto(x.Id, x.AlvoId, x.Operacao, x.Inicial, x.Proxima, x.Falhas, x.Situacao, x.UltimoErro))
            .ToArray();
        return new(ultimaValida, painel.Desatualizado(ultimaValida), cargas.FirstOrDefault(), cargas, outbox,
            repo.Consultar<OutboxSync>().Count(x => x.Situacao == SituacaoSync.Pendente),
            repo.Consultar<OutboxSync>().Count(x => x.Situacao == SituacaoSync.Falhou));
    }

    public InconsistenciaDto[] Inconsistencias(Sessao sessao, Guid cargaId)
    {
        escopo.Exigir(sessao, Perfil.Administrador);
        return repo.Consultar<Inconsistencia>().Where(x => x.CargaId == cargaId).OrderBy(x => x.Registro)
            .Select(x => new InconsistenciaDto(x.Registro, x.Campo, x.Descricao)).ToArray();
    }

    /// <summary>UC09 A1: o Administrador pede o reprocessamento manual, fora da janela da madrugada.</summary>
    public async Task<CargaDto> Reprocessar(Sessao sessao, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.Administrador);
        var resultado = await carga.Carregar(ct, sessao.Login, manual: true);
        auditoria.Registrar(sessao.Login, "Reprocessar carga do CMCE", resultado.Id, null, resultado.Resultado.ToString());
        await repo.Salvar(ct);
        return Dto(resultado);
    }

    /// <summary>R02: depois das tentativas automáticas, o evento com falha volta para a fila de envio.</summary>
    public async Task<int> ReprocessarOutbox(Sessao sessao, Guid? id, CancellationToken ct)
    {
        escopo.Exigir(sessao, Perfil.Administrador);
        var consulta = repo.Consultar<OutboxSync>().Where(x => x.Situacao == SituacaoSync.Falhou);
        if (id is { } evento) consulta = consulta.Where(x => x.Id == evento);
        var falhos = consulta.ToArray();
        if (falhos.Length == 0) throw new RegraException("Não há eventos com falha para reprocessar.");
        var agora = relogio.GetUtcNow();
        foreach (var x in falhos)
        {
            x.Reprocessar(agora);
            auditoria.Registrar(sessao.Login, "Reprocessar sincronização", x.Id, SituacaoSync.Falhou.ToString(), SituacaoSync.Pendente.ToString());
        }
        await repo.Salvar(ct);
        return falhos.Length;
    }

    private static CargaDto Dto(Carga x) => new(x.Id, x.Instante, x.Fim, x.Resultado, x.Volume, x.Rejeitados, x.Causa, x.Autor, x.Manual);
}
