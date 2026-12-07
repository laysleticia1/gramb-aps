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

    public static object?[] Valores(IndicadorDto x) =>
    [
        x.Item, x.Geres, x.Unidade, x.ListaTotal, x.Oferta, x.TaxaOcupacao, x.Demanda,
        x.Fila, x.VagasLivres, x.Cobertura, x.Score, x.Faixa?.ToString() ?? "Indisponível",
        Diagnostico(x.Diagnostico), x.PerdaPrimaria, x.PerdaSecundaria
    ];

    public static bool Percentual(int coluna) => coluna is 5 or 13 or 14;

    public static string[] Textos(IndicadorDto x) => Valores(x).Select((valor, coluna) => valor switch
    {
        int inteiro => inteiro.ToString("N0", Pt),
        decimal numero => numero.ToString(Percentual(coluna) ? "0.#%" : "0.##", Pt),
        string texto => texto,
        _ => "N/A"
    }).ToArray();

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
        pagina.DefaultTextStyle(x => x.FontSize(7.5f).FontColor("#243444"));
        pagina.Header().PaddingBottom(8).Column(c =>
        {
            c.Item().Text(r.Titulo).FontSize(14).Bold().FontColor("#17354D");
            c.Item().Text(ColunasPainel.Cabecalho(r));
        });
        pagina.Content().Table(tabela =>
        {
            tabela.ColumnsDefinition(c =>
            {
                c.RelativeColumn(2.2f);
                c.RelativeColumn(1.8f);
                c.RelativeColumn(2f);
                for (var i = 3; i < ColunasPainel.Nomes.Length; i++)
                    c.RelativeColumn(i switch { 11 => 1.45f, 12 => 1.65f, 14 => 1.25f, _ => 1f });
            });
            tabela.Header(h =>
            {
                foreach (var nome in ColunasPainel.Nomes)
                    h.Cell().Background("#EAF0F5").Padding(3).Text(nome).Bold().FontColor("#17354D");
            });
            foreach (var linha in r.Linhas)
            foreach (var valor in ColunasPainel.Textos(linha))
                tabela.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3).Text(valor);
            if (r.Total is { } total)
                foreach (var valor in ColunasPainel.Textos(total))
                    tabela.Cell().Background("#EDF5F4").Padding(3).Text(valor).Bold();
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
        var ultimaColuna = ColunasPainel.Nomes.Length;
        planilha.Style.Font.FontColor = XLColor.FromHtml("#243444");
        for (var linha = 1; linha <= 3; linha++)
            planilha.Range(linha, 1, linha, ultimaColuna).Merge();
        planilha.Cell(1, 1).Value = r.Titulo;
        planilha.Cell(1, 1).Style.Font.Bold = true;
        planilha.Cell(1, 1).Style.Font.FontSize = 15;
        planilha.Cell(1, 1).Style.Font.FontColor = XLColor.FromHtml("#17354D");
        planilha.Row(1).Height = 23;
        planilha.Cell(2, 1).Value = ColunasPainel.Cabecalho(r);
        planilha.Cell(3, 1).Value = ColunasPainel.Rodape(r);

        const int inicio = 5;
        var cabecalho = planilha.Range(inicio, 1, inicio, ultimaColuna);
        cabecalho.Style.Font.Bold = true;
        cabecalho.Style.Font.FontColor = XLColor.FromHtml("#17354D");
        cabecalho.Style.Fill.BackgroundColor = XLColor.FromHtml("#EAF0F5");
        planilha.Row(inicio).Height = 21;
        for (var c = 0; c < ColunasPainel.Nomes.Length; c++)
            planilha.Cell(inicio, c + 1).Value = ColunasPainel.Nomes[c];
        IndicadorDto[] linhas = r.Total is { } total ? [.. r.Linhas, total] : r.Linhas;
        for (var l = 0; l < linhas.Length; l++)
        {
            var valores = ColunasPainel.Valores(linhas[l]);
            for (var c = 0; c < valores.Length; c++)
            {
                var celula = planilha.Cell(inicio + 1 + l, c + 1);
                switch (valores[c])
                {
                    case int inteiro:
                        celula.Value = inteiro;
                        celula.Style.NumberFormat.Format = "#,##0";
                        break;
                    case decimal numero:
                        celula.Value = (double)numero;
                        celula.Style.NumberFormat.Format = ColunasPainel.Percentual(c) ? "0.0%" : "0.00";
                        break;
                    default:
                        celula.Value = valores[c] as string ?? "N/A";
                        break;
                }
            }
            if (l % 2 == 1)
                planilha.Range(inicio + 1 + l, 1, inicio + 1 + l, ultimaColuna).Style.Fill.BackgroundColor = XLColor.FromHtml("#F4F7F9");
        }
        if (r.Total is not null)
        {
            var faixaTotal = planilha.Range(inicio + linhas.Length, 1, inicio + linhas.Length, ultimaColuna);
            faixaTotal.Style.Font.Bold = true;
            faixaTotal.Style.Fill.BackgroundColor = XLColor.FromHtml("#EDF5F4");
        }
        planilha.Columns(1, ultimaColuna).Width = 16;
        planilha.Column(1).Width = 22;
        planilha.Columns(2, 3).Width = 29;
        planilha.Column(11).Width = 20;
        planilha.Column(13).Width = 29;
        planilha.Column(15).Width = 20;
        planilha.SheetView.FreezeRows(inicio);

        using var memoria = new MemoryStream();
        pasta.SaveAs(memoria);
        return memoria.ToArray();
    }
}
