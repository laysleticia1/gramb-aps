namespace Gramb.Domain;

public enum Perfil { Administrador, GestorGramb, GestorGeres, OperadorSms, OperadorCentral, OperadorUe, MedicoRegulador }
public enum Estado { Rascunho, AguardandoAvaliacao, Autorizada, Rejeitada, Retornada, Cancelada, Marcada, Realizada, Faltou }
public enum SituacaoMarcacao { Ativa, Desmarcada, Realizada, Faltou }
public enum Faixa { Verde, Amarelo, Laranja, Vermelho }
public enum Diagnostico { Equilibrio, SobreofertaGerenciada, ParadoxoOperacional, VazioAssistencial }
public enum SituacaoSync { Pendente, Enviado, Falhou }

public sealed class RegraException(string mensagem) : Exception(mensagem);

public static class ReferenciaDemo
{
    public const string Geres = "Geres Demonstração";
    public const string Municipio = "Município Demonstração";
    public const string Unidade = "Unidade Demonstração";
    public const string GeresII = "Geres Demonstração II";
    public const string UnidadeII = "Unidade Demonstração II";
}

public sealed record Usuario(Guid Id, string Login, string SenhaHash, Perfil Perfil, string? Territorio);
public sealed record ItemAgendamento(Guid Id, string Nome);
public sealed record Paciente(Guid Id, string Codigo, string Nome, string Municipio);
public sealed record Agenda(Guid Id, Guid ItemId, DateOnly Competencia, string Unidade, string Geres);
public sealed record Carga(Guid Id, DateTimeOffset Instante);
public sealed record HistoricoEstado(Guid Id, Guid SolicitacaoId, Estado Estado, string Autor, DateTimeOffset Instante, string? Motivo);
public sealed record Auditoria(Guid Id, string Autor, string Operacao, Guid Alvo, DateTimeOffset Instante, string? Anterior,
    string? Novo = null);

/// <summary>Registro da unidade (UC35/UC36). A falta automática (RN11, P-C11) pode ser corrigida pela unidade.</summary>
public sealed record Atendimento(Guid Id, Guid AgendamentoId, bool Compareceu, DateTimeOffset Instante,
    bool Automatico = false, string? Motivo = null)
{
    public bool Compareceu { get; private set; } = Compareceu;
    public string? Motivo { get; private set; } = Motivo;
    public DateTimeOffset? CorrigidoEm { get; private set; }

    public void CorrigirFaltaAutomatica(DateTimeOffset agora, TimeSpan prazo, string motivo)
    {
        if (!Automatico || Compareceu)
            throw new RegraException("Só a falta registrada automaticamente pode ser corrigida.");
        if (agora - Instante > prazo)
            throw new RegraException("O prazo para corrigir a falta automática terminou.");
        if (string.IsNullOrWhiteSpace(motivo)) throw new RegraException("Informe o motivo da correção.");
        Compareceu = true;
        Motivo = motivo;
        CorrigidoEm = agora;
    }
}

/// <summary>Faixas do score de risco (RN02, P-C03). Os valores vêm do ParametroService (AD08).</summary>
public sealed record FaixasRisco(decimal VerdeAte, decimal AmareloAte, decimal LaranjaAte)
{
    public Faixa Classificar(decimal score) =>
        score <= VerdeAte ? Faixa.Verde : score <= AmareloAte ? Faixa.Amarelo : score <= LaranjaAte ? Faixa.Laranja : Faixa.Vermelho;
}

/// <summary>Limiares vigentes do diagnóstico assistencial (RN03, UC06).</summary>
public sealed record Limiares(decimal OcupacaoMinima, decimal CoberturaMaxima)
{
    public Diagnostico Diagnosticar(decimal ocupacao, decimal cobertura) => (ocupacao >= OcupacaoMinima, cobertura >= CoberturaMaxima) switch
    {
        (true, true) => Diagnostico.Equilibrio,
        (false, true) => Diagnostico.SobreofertaGerenciada,
        (false, false) => Diagnostico.ParadoxoOperacional,
        (true, false) => Diagnostico.VazioAssistencial
    };
}

/// <summary>Parâmetro configurável que classifica indicadores (UC06): OcupacaoMinima ou CoberturaMaxima.</summary>
public sealed record Limiar(Guid Id, string Nome, decimal Valor)
{
    public const string OcupacaoMinima = "OcupacaoMinima";
    public const string CoberturaMaxima = "CoberturaMaxima";
    public decimal Valor { get; private set; } = Valor;
    public string? AtualizadoPor { get; private set; }
    public DateTimeOffset? AtualizadoEm { get; private set; }

    public void Atualizar(decimal valor, decimal minimo, decimal maximo, string autor, DateTimeOffset agora)
    {
        if (valor < minimo || valor > maximo)
            throw new RegraException($"{Nome}: valor fora da faixa permitida ({minimo:0.##} a {maximo:0.##}).");
        Valor = valor;
        AtualizadoPor = autor;
        AtualizadoEm = agora;
    }
}

/// <summary>Indicadores de um item, unidade e competência, gravados na carga (AD09) e calculados pela RN01.</summary>
public sealed class Indicador(Guid id, Guid itemId, string unidade, string geres, DateOnly competencia)
{
    public Guid Id { get; private set; } = id;
    public Guid ItemId { get; private set; } = itemId;
    public string Unidade { get; private set; } = unidade;
    public string Geres { get; private set; } = geres;
    public DateOnly Competencia { get; private set; } = competencia;
    public int ListaTotal { get; private set; }
    public int Oferta { get; private set; }
    public int Ocupacao { get; private set; }
    public int Demanda { get; private set; }
    public int Fila { get; private set; }
    public int Faltas { get; private set; }
    public int Realizados { get; private set; }
    public int Entradas { get; private set; }
    public int Saidas { get; private set; }
    public decimal? Score { get; private set; }
    public Faixa? Faixa { get; private set; }
    public Diagnostico? Diagnostico { get; private set; }

    public static decimal? Dividir(int numerador, int denominador) =>
        denominador == 0 ? null : Math.Round((decimal)numerador / denominador, 4);

    public void Atualizar(int listaTotal, int oferta, int ocupacao, int demanda, int fila, int faltas, int realizados,
        int entradas, int saidas)
    {
        if (new[] { listaTotal, oferta, ocupacao, demanda, fila, faltas, realizados, entradas, saidas }.Any(x => x < 0))
            throw new RegraException("Indicador com valor negativo.");
        (ListaTotal, Oferta, Ocupacao, Demanda, Fila, Faltas, Realizados, Entradas, Saidas) =
            (listaTotal, oferta, ocupacao, demanda, fila, faltas, realizados, entradas, saidas);
    }

    // RN01: divisão por zero resulta em "não aplicável" (null), nunca zero nem erro.
    public int VagasLivres => Oferta - Ocupacao;
    public decimal? TaxaOcupacao => Dividir(Ocupacao, Oferta);
    public decimal? PerdaPrimaria => Dividir(Oferta - Ocupacao, Oferta);
    public decimal? PerdaSecundaria => Dividir(Faltas, Ocupacao);
    public decimal? Cobertura => Dividir(Oferta, Demanda);
    public decimal? PressaoFila => Dividir(Fila, Demanda);
    public decimal? OfertaVersusFila => Dividir(Oferta, Fila);
    public decimal? MesesParaZerar => Dividir(Fila, VagasLivres);
    public int CrescimentoMensal => Demanda - Oferta;
    public bool OfertaInsuficiente => Oferta <= Demanda;
    public decimal? PrazoRealista => OfertaInsuficiente ? null : Dividir(Fila, Oferta - Demanda);

    /// <summary>RN02 (score = pressão da fila) e RN03 (diagnóstico). Sem dado suficiente não inventa classe (UC04 A1/E1).</summary>
    public void Classificar(FaixasRisco faixas, Limiares limiares)
    {
        Score = PressaoFila;
        Faixa = Score is { } score ? faixas.Classificar(score) : null;
        Diagnostico = TaxaOcupacao is { } ocupacao && Cobertura is { } cobertura ? limiares.Diagnosticar(ocupacao, cobertura) : null;
    }

    /// <summary>RN04: especialidade crítica quando a faixa é vermelha ou o diagnóstico é Vazio Assistencial.</summary>
    public bool Critico => Faixa == Domain.Faixa.Vermelho || Diagnostico == Domain.Diagnostico.VazioAssistencial;
}

/// <summary>Alerta de especialidade crítica (UC07, AD12): só dentro do sistema, um por ciclo de carga.</summary>
public sealed record Alerta(Guid Id, Guid CargaId, Guid ItemId, string Unidade, string Geres, DateOnly Competencia,
    decimal? Score, Faixa? Faixa, Diagnostico? Diagnostico, DateTimeOffset CriadoEm)
{
    public DateTimeOffset? LidoEm { get; private set; }
    public string? LidoPor { get; private set; }

    /// <summary>P-C05: o alerta é lido quando o gestor o abre; continua identificável depois (A1).</summary>
    public void Ler(string login, DateTimeOffset agora)
    {
        if (LidoEm is not null) return;
        LidoEm = agora;
        LidoPor = login;
    }
}

public sealed record EntradaFila(Guid Id, Guid SolicitacaoId, Guid ItemId, string Municipio,
    int Prioridade, DateTimeOffset AutorizadaEm, long Ordem)
{
    public bool Ativa { get; set; } = true;
}

public sealed record OutboxSync(Guid Id, Guid AgendamentoId, string Operacao, DateTimeOffset Inicial)
{
    public DateTimeOffset Proxima { get; set; } = Inicial;
    public int Falhas { get; set; }
    public SituacaoSync Situacao { get; set; }
    public string? UltimoErro { get; set; }
}

public sealed record Vaga(Guid Id, Guid AgendaId, DateTimeOffset Horario)
{
    public bool Ocupada { get; private set; }
    public long Version { get; private set; }

    public void Ocupar()
    {
        if (Ocupada) throw new RegraException("A vaga já está ocupada.");
        Ocupada = true;
        Version++;
    }

    public void Liberar()
    {
        Ocupada = false;
        Version++;
    }
}

public sealed record Cota(Guid Id, Guid ItemId, string Geres, string? Municipio, DateOnly Competencia, int Quantidade)
{
    public int Usadas { get; private set; }
    public int Saldo => Quantidade - Usadas;
    public long Version { get; private set; }

    public void Debitar()
    {
        if (Saldo <= 0) throw new RegraException("Cota esgotada. Solicite o remanejamento de vagas à gestão (UC22).");
        Usadas++;
        Version++;
    }

    public void Restituir()
    {
        if (Usadas <= 0) throw new RegraException("A cota não possui utilização para restituir.");
        Usadas--;
        Version++;
    }
}

public sealed record Agendamento(Guid Id, Guid SolicitacaoId, Guid VagaId, Guid CotaId)
{
    public SituacaoMarcacao Situacao { get; set; }
}

public sealed record Solicitacao(Guid Id, Guid PacienteId, Guid ItemId, string Municipio,
    int Prioridade, string Justificativa, string DadosClinicos)
{
    public string Justificativa { get; private set; } = Justificativa;
    public string DadosClinicos { get; private set; } = DadosClinicos;
    public Estado Estado { get; private set; } = Estado.Rascunho;
    public string? Motivo { get; private set; }

    public HistoricoEstado Reenviar(string justificativa, string dadosClinicos, string autor, DateTimeOffset instante)
    {
        if (Estado is not (Estado.Retornada or Estado.Rascunho))
            throw new RegraException("Somente rascunhos e solicitações retornadas podem ser enviados.");
        if (string.IsNullOrWhiteSpace(justificativa) || string.IsNullOrWhiteSpace(dadosClinicos))
            throw new RegraException("Preencha a justificativa e os dados clínicos fictícios.");
        if (Estado == Estado.Retornada && Justificativa == justificativa && DadosClinicos == dadosClinicos)
            throw new RegraException("Ajuste o pedido antes de reenviar.");

        Justificativa = justificativa;
        DadosClinicos = dadosClinicos;
        return Transitar(Estado.AguardandoAvaliacao, autor, instante);
    }

    public HistoricoEstado Transitar(Estado destino, string autor, DateTimeOffset instante, string? motivo = null)
    {
        var permitida = (Estado, destino) switch
        {
            (Estado.Rascunho or Estado.Retornada, Estado.AguardandoAvaliacao) => true,
            (Estado.Retornada, Estado.Cancelada) => true,
            (Estado.AguardandoAvaliacao, Estado.Autorizada or Estado.Rejeitada or Estado.Retornada) => true,
            (Estado.Autorizada, Estado.Marcada) => true,
            (Estado.Marcada, Estado.Autorizada or Estado.Realizada or Estado.Faltou) => true,
            _ => false
        };

        if (!permitida) throw new RegraException("Transição de solicitação inválida.");
        if (destino is Estado.Retornada or Estado.Rejeitada or Estado.Cancelada && string.IsNullOrWhiteSpace(motivo))
            throw new RegraException("Informe o motivo.");

        Estado = destino;
        Motivo = motivo;
        return new(Guid.NewGuid(), Id, destino, autor, instante, motivo);
    }

    /// <summary>UC36 A2 e P-C11: a unidade corrige a falta automática. É a única saída do estado "faltou" [validar RN06].</summary>
    public HistoricoEstado CorrigirFaltaAutomatica(string autor, DateTimeOffset instante, string motivo)
    {
        if (Estado != Estado.Faltou) throw new RegraException("A solicitação não está registrada como falta.");
        Estado = Estado.Realizada;
        Motivo = motivo;
        return new(Guid.NewGuid(), Id, Estado.Realizada, autor, instante, motivo);
    }
}
