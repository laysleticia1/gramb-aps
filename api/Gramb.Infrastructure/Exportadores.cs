using System.Globalization;
using ClosedXML.Excel;
using Gramb.Application;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Gramb.Infrastructure;

/// <summary>Colunas comuns aos dois formatos: só agregados por especialidade e território (RNF04, D10).</summary>
internal static class ColunasPainel
{
    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");

    public static readonly string[] Nomes =
    [
        "Especialidade", "Geres", "Unidade", "Lista total", "Oferta", "Ocupação", "Demanda", "Fila", "Vagas livres",
        "Cobertura", "Pressão (score)", "Faixa", "Diagnóstico", "Perda primária", "Perda secundária"
    ];

    public static string[] Valores(IndicadorDto x) =>
    [
        x.Item, x.Geres, x.Unidade, Inteiro(x.ListaTotal), Inteiro(x.Oferta), Percentual(x.TaxaOcupacao), Inteiro(x.Demanda),
        Inteiro(x.Fila), Inteiro(x.VagasLivres), Decimal(x.Cobertura), Decimal(x.Score), x.Faixa?.ToString() ?? "Indisponível",
        Diagnostico(x.Diagnostico), Percentual(x.PerdaPrimaria), Percentual(x.PerdaSecundaria)
    ];

    private static string Diagnostico(Gramb.Domain.Diagnostico? d) => d switch
    {
        Gramb.Domain.Diagnostico.Equilibrio => "Equilíbrio",
        Gramb.Domain.Diagnostico.SobreofertaGerenciada => "Sobreoferta Gerenciada",
        Gramb.Domain.Diagnostico.ParadoxoOperacional => "Paradoxo Operacional",
        Gramb.Domain.Diagnostico.VazioAssistencial => "Vazio Assistencial",
        _ => "Indisponível"
    };

    public static string Cabecalho(RelatorioPainel r) =>
        $"Competência: {r.Competencia:MM/yyyy} · Escopo: {r.Escopo} · {r.Filtros}";

    public static string Rodape(RelatorioPainel r) =>
        $"Última carga do CMCE: {(r.UltimaCarga is { } c ? c.ToString("dd/MM/yyyy HH:mm", Pt) + " UTC" : "não disponível")} · " +
        $"Gerado em {r.GeradoEm.ToString("dd/MM/yyyy HH:mm", Pt)} UTC · Dados agregados, sem identificação de pacientes.";

    private static string Inteiro(int valor) => valor.ToString("N0", Pt);
    private static string Decimal(decimal? valor) => valor is { } v ? v.ToString("0.##", Pt) : "N/A";
    private static string Percentual(decimal? valor) => valor is { } v ? v.ToString("0.#%", Pt) : "N/A";
}

/// <summary>UC08 A1: PDF com QuestPDF (AD11). Licença Community, gratuita para uso acadêmico.</summary>
public sealed class ExportadorPdf : IExportador
{
    static ExportadorPdf() => QuestPDF.Settings.License = LicenseType.Community;

    public string Formato => "pdf";
    public string TipoConteudo => "application/pdf";
    public string Extensao => "pdf";

    public byte[] Gerar(RelatorioPainel r) => Document.Create(documento => documento.Page(pagina =>
    {
        pagina.Size(PageSizes.A4.Landscape());
        pagina.Margin(24);
        pagina.DefaultTextStyle(x => x.FontSize(7.5f));
        pagina.Header().PaddingBottom(8).Column(c =>
        {
            c.Item().Text(r.Titulo).FontSize(14).Bold();
            c.Item().Text(ColunasPainel.Cabecalho(r));
        });
        pagina.Content().Table(tabela =>
        {
            tabela.ColumnsDefinition(c =>
            {
                c.RelativeColumn(2.2f);
                c.RelativeColumn(1.8f);
                c.RelativeColumn(2f);
                for (var i = 3; i < ColunasPainel.Nomes.Length; i++) c.RelativeColumn(i is 11 or 12 ? 1.6f : 1f);
            });
            tabela.Header(h =>
            {
                foreach (var nome in ColunasPainel.Nomes)
                    h.Cell().Background(Colors.Grey.Lighten3).Padding(3).Text(nome).Bold();
            });
            foreach (var linha in r.Linhas)
            foreach (var valor in ColunasPainel.Valores(linha))
                tabela.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3).Text(valor);
            if (r.Total is { } total)
                foreach (var valor in ColunasPainel.Valores(total))
                    tabela.Cell().Background(Colors.Grey.Lighten4).Padding(3).Text(valor).Bold();
        });
        pagina.Footer().Column(c =>
        {
            c.Item().Text(ColunasPainel.Rodape(r)).FontSize(7);
            c.Item().AlignRight().Text(t =>
            {
                t.Span("Página ");
                t.CurrentPageNumber();
                t.Span(" de ");
                t.TotalPages();
            });
        });
    })).GeneratePdf();
}

/// <summary>UC08 A2: planilha .xlsx com ClosedXML (AD11).</summary>
public sealed class ExportadorPlanilha : IExportador
{
    public string Formato => "xlsx";
    public string TipoConteudo => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public string Extensao => "xlsx";

    public byte[] Gerar(RelatorioPainel r)
    {
        using var pasta = new XLWorkbook();
        var planilha = pasta.Worksheets.Add("Painel");
        planilha.Cell(1, 1).Value = r.Titulo;
        planilha.Cell(1, 1).Style.Font.Bold = true;
        planilha.Cell(2, 1).Value = ColunasPainel.Cabecalho(r);
        planilha.Cell(3, 1).Value = ColunasPainel.Rodape(r);

        const int inicio = 5;
        for (var c = 0; c < ColunasPainel.Nomes.Length; c++)
        {
            planilha.Cell(inicio, c + 1).Value = ColunasPainel.Nomes[c];
            planilha.Cell(inicio, c + 1).Style.Font.Bold = true;
            planilha.Cell(inicio, c + 1).Style.Fill.BackgroundColor = XLColor.LightGray;
        }
        IndicadorDto[] linhas = r.Total is { } total ? [.. r.Linhas, total] : r.Linhas;
        for (var l = 0; l < linhas.Length; l++)
        {
            var valores = ColunasPainel.Valores(linhas[l]);
            for (var c = 0; c < valores.Length; c++) planilha.Cell(inicio + 1 + l, c + 1).Value = valores[c];
        }
        if (r.Total is not null) planilha.Row(inicio + linhas.Length).Style.Font.Bold = true;
        planilha.Columns(1, ColunasPainel.Nomes.Length).Width = 16;

        using var memoria = new MemoryStream();
        pasta.SaveAs(memoria);
        return memoria.ToArray();
    }
}
