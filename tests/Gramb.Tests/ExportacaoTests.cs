using ClosedXML.Excel;
using Gramb.Application;
using Gramb.Domain;
using Gramb.Infrastructure;
using Xunit;

namespace Gramb.Tests;

/// <summary>UC08: PDF e planilha com filtros, data da carga e só agregados (RNF04, AD11).</summary>
public sealed class ExportacaoTests
{
    private static RelatorioPainel Relatorio()
    {
        var indicador = new Indicador(Guid.NewGuid(), Guid.NewGuid(), "Unidade Demonstração", "Geres Demonstração", new(2026, 12, 1));
        indicador.Atualizar(120, 60, 50, 80, 100, 5, 45, 30, 50);
        indicador.Classificar(new FaixasRisco(1.5m, 3m, 5m), new Limiares(0.7m, 1.3m));
        var linha = IndicadorDto.De(indicador, "Cardiologia");
        return new("Painel de gestão da oferta ambulatorial", "Estadual", "Especialidade: todas", new(2026, 12, 1),
            DateTimeOffset.UtcNow.AddHours(-1), DateTimeOffset.UtcNow, [linha], linha);
    }

    [Fact]
    public void PdfEGerado()
    {
        var bytes = new ExportadorPdf().Gerar(Relatorio());
        Assert.True(bytes.Length > 1000);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
    }

    [Fact]
    public void PlanilhaTrazFiltrosCargaEApenasAgregados()
    {
        var bytes = new ExportadorPlanilha().Gerar(Relatorio());
        using var pasta = new XLWorkbook(new MemoryStream(bytes));
        var planilha = pasta.Worksheet("Painel");
        var textos = planilha.CellsUsed().Select(c => c.GetString()).ToArray();
        Assert.Equal(XLDataType.Number, planilha.Cell("E6").DataType);
        Assert.Equal(60d, planilha.Cell("E6").GetDouble());
        Assert.Equal(0.75d, planilha.Cell("J6").GetDouble());
        Assert.Equal(1.25d, planilha.Cell("K6").GetDouble());
        Assert.Equal(XLDataType.Number, planilha.Cell("F6").DataType);
        Assert.Equal("0.0%", planilha.Cell("F6").Style.NumberFormat.Format);
        Assert.Contains(textos, t => t.Contains("Especialidade: todas"));
        Assert.Contains(textos, t => t.Contains("Última carga do CMCE"));
        Assert.Contains("Cardiologia", textos);
        Assert.Contains("Verde", textos);              // score = fila ÷ demanda = 100 ÷ 80 = 1,25 (RN02)
        Assert.Contains("Vazio Assistencial", textos); // ocupação 83% ≥ 70% e cobertura 0,75 < 1,30 (RN03)
        Assert.DoesNotContain("Paciente", textos);                              // nenhuma coluna de paciente
        Assert.DoesNotContain(textos, t => t.Contains("Fictício") || t.Contains("DEMO-")); // nenhum nome ou código
    }
}
