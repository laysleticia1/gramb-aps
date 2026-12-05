using Gramb.Application;
using Gramb.Domain;

namespace Gramb.Infrastructure;

public interface ICmceClient
{
    IReadOnlyList<ItemAgendamento> LerItens();
    Task Receber(Guid eventoId, Guid agendamentoId, string operacao, CancellationToken ct);
}

public sealed class CmceGateway(ICmceClient client) : ICmceGateway
{
    public IReadOnlyList<ItemAgendamento> LerItens() => client.LerItens();
    public Task Enviar(OutboxSync evento, CancellationToken ct) =>
        client.Receber(evento.Id, evento.AgendamentoId, evento.Operacao, ct);
}

public sealed class CmceSimulado(bool indisponivel) : ICmceClient
{
    private readonly HashSet<Guid> recebidos = [];

    public IReadOnlyList<ItemAgendamento> LerItens() =>
    [
        new(Guid.Parse("b59ca706-be97-4a1d-be05-6aafa9b77001"), "Cardiologia"),
        new(Guid.Parse("b59ca706-be97-4a1d-be05-6aafa9b77002"), "Oftalmologia"),
        new(Guid.Parse("b59ca706-be97-4a1d-be05-6aafa9b77003"), "Ortopedia")
    ];

    public Task Receber(Guid eventoId, Guid agendamentoId, string operacao, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (indisponivel) throw new HttpRequestException("CMCE simulado indisponível.");
        if (operacao is not ("marcar" or "desmarcar") || agendamentoId == Guid.Empty)
            throw new InvalidOperationException("Evento fora do contrato simulado.");
        recebidos.Add(eventoId);
        return Task.CompletedTask;
    }
}
