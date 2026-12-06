using Gramb.Application;
using Gramb.Domain;

namespace Gramb.Infrastructure;

public interface ICmceClient
{
    IReadOnlyList<ItemAgendamento> LerItens();
    LoteCmce LerMovimentos(DateOnly competenciaAtual, int meses);
    Task Receber(Guid eventoId, Guid agendamentoId, string operacao, CancellationToken ct);
}

public sealed class CmceGateway(ICmceClient client) : ICmceGateway
{
    public IReadOnlyList<ItemAgendamento> LerItens() => client.LerItens();
    public LoteCmce LerMovimentos(DateOnly competenciaAtual, int meses) => client.LerMovimentos(competenciaAtual, meses);
    public Task Enviar(OutboxSync evento, CancellationToken ct) =>
        client.Receber(evento.Id, evento.AlvoId, evento.Operacao, ct);
}

/// <summary>CMCE simulado (Arquitetura R01): catálogo e movimento mensal agregado, todos fictícios e determinísticos.</summary>
/// <param name="indisponivel">Falha no envio de marcações (Outbox, AD04).</param>
/// <param name="falharCarga">CMCE fora do ar na leitura (UC09 E1).</param>
/// <param name="registrosInvalidos">Inclui registros inválidos no lote para demonstrar o isolamento (UC09 A2, P-C09).</param>
public sealed class CmceSimulado(bool indisponivel, bool falharCarga = false, bool registrosInvalidos = false) : ICmceClient
{
    private readonly HashSet<Guid> recebidos = [];

    private static readonly ItemAgendamento[] Itens =
    [
        new(Guid.Parse("b59ca706-be97-4a1d-be05-6aafa9b77001"), "Cardiologia"),
        new(Guid.Parse("b59ca706-be97-4a1d-be05-6aafa9b77002"), "Oftalmologia"),
        new(Guid.Parse("b59ca706-be97-4a1d-be05-6aafa9b77003"), "Ortopedia")
    ];

    // Perfis fictícios por item: oferta, ocupação (%), demanda e fila base. Geram faixas e diagnósticos variados (RN02, RN03).
    private static readonly Dictionary<string, (int Oferta, int Ocupacao, int Demanda, int Fila)> Perfis = new()
    {
        ["Cardiologia"] = (60, 92, 80, 420),   // oferta < demanda, fila alta: Vazio Assistencial, vermelho
        ["Oftalmologia"] = (90, 85, 60, 70),   // equilíbrio, verde
        ["Ortopedia"] = (70, 55, 45, 190)      // oferta cobre, ocupação baixa: Sobreoferta/Paradoxo, laranja
    };

    public IReadOnlyList<ItemAgendamento> LerItens() =>
        falharCarga ? throw new HttpRequestException("CMCE simulado indisponível para leitura.") : Itens;

    public LoteCmce LerMovimentos(DateOnly competenciaAtual, int meses)
    {
        if (falharCarga) throw new HttpRequestException("CMCE simulado indisponível para leitura.");
        var lista = Gerar(competenciaAtual, meses);
        if (registrosInvalidos)
            lista.AddRange(
            [
                new(Guid.Parse("00000000-0000-0000-0000-00000000dead"), ReferenciaDemo.UnidadeII, ReferenciaDemo.GeresII,
                    competenciaAtual, 5, 10, 5, 5, 5, 0, 5, 1, 1),
                new(Itens[0].Id, ReferenciaDemo.UnidadeII, ReferenciaDemo.GeresII, competenciaAtual.AddMonths(-1),
                    5, 10, 15, 5, 5, 0, 5, 1, 1)
            ]);
        return new(LoteCmce.VersaoSuportada, lista);
    }

    private static List<MovimentoCmce> Gerar(DateOnly competenciaAtual, int meses)
    {
        var unidades = new[] { (ReferenciaDemo.Unidade, ReferenciaDemo.Geres, 1.0), (ReferenciaDemo.UnidadeII, ReferenciaDemo.GeresII, 0.7) };
        var lista = new List<MovimentoCmce>();
        for (var i = meses; i >= 0; i--)
        {
            var competencia = competenciaAtual.AddMonths(-i);
            foreach (var item in Itens)
            foreach (var (unidade, geres, escala) in unidades)
            {
                var p = Perfis[item.Nome];
                var variacao = 1 + ((competencia.Month * 7 + item.Nome.Length + unidade.Length) % 9 - 4) / 40.0;
                int Valor(int baseValor) => Math.Max(0, (int)Math.Round(baseValor * escala * variacao));
                var oferta = Valor(p.Oferta);
                var ocupacao = (int)Math.Round(oferta * Math.Min(1.0, p.Ocupacao / 100.0 * variacao));
                var faltas = (int)Math.Round(ocupacao * 0.12);
                var realizados = unidade == ReferenciaDemo.UnidadeII && i == 0 ? 0 : ocupacao - faltas;
                var fila = Valor(p.Fila + (meses - i) * 6);
                var demanda = Valor(p.Demanda);
                lista.Add(new(item.Id, unidade, geres, competencia, fila + Valor(p.Demanda / 3), oferta, ocupacao, demanda,
                    fila, faltas, realizados, Valor((int)(p.Demanda * 0.9)), ocupacao));
            }
        }
        return lista;
    }

    public Task Receber(Guid eventoId, Guid agendamentoId, string operacao, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (indisponivel) throw new HttpRequestException("CMCE simulado indisponível.");
        // Contrato simulado (P-C01): o GRAMB escreve no CMCE marcações, desmarcações e agendas (UC17, UC18, UC34).
        if (operacao is not ("marcar" or "desmarcar" or "registrarAgenda" or "atualizarAgenda") || agendamentoId == Guid.Empty)
            throw new InvalidOperationException("Evento fora do contrato simulado.");
        recebidos.Add(eventoId);
        return Task.CompletedTask;
    }
}
