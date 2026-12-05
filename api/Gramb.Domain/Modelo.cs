namespace Gramb.Domain;

public enum Perfil { Administrador, GestorGramb, GestorGeres, OperadorSms, OperadorCentral, OperadorUe, MedicoRegulador }
public enum Estado { Rascunho, AguardandoAvaliacao, Autorizada, Rejeitada, Retornada, Cancelada, Marcada, Realizada, Faltou }
public enum SituacaoMarcacao { Ativa, Desmarcada, Realizada, Faltou }

public sealed class RegraException(string mensagem) : Exception(mensagem);

public static class ReferenciaDemo
{
    public const string Geres = "Geres Demonstração";
    public const string Municipio = "Município Demonstração";
    public const string Unidade = "Unidade Demonstração";
}

public sealed record Usuario(Guid Id, string Login, string SenhaHash, Perfil Perfil, string? Territorio);
public sealed record ItemAgendamento(Guid Id, string Nome);
public sealed record Paciente(Guid Id, string Codigo, string Nome, string Municipio);
public sealed record Agenda(Guid Id, Guid ItemId, DateOnly Competencia, string Unidade, string Geres);
public sealed record Carga(Guid Id, DateTimeOffset Instante);
public sealed record HistoricoEstado(Guid Id, Guid SolicitacaoId, Estado Estado, string Autor, DateTimeOffset Instante, string? Motivo);
public sealed record Auditoria(Guid Id, string Autor, string Operacao, Guid Alvo, DateTimeOffset Instante, string? Anterior);
public sealed record Atendimento(Guid Id, Guid AgendamentoId, bool Compareceu, DateTimeOffset Instante);
public sealed class Indicador(Guid id, Guid itemId, string unidade, string geres, int oferta, int ocupacao, int fila, int faltas)
{
    public Guid Id { get; private set; } = id;
    public Guid ItemId { get; private set; } = itemId;
    public string Unidade { get; private set; } = unidade;
    public string Geres { get; private set; } = geres;
    public int Oferta { get; private set; } = oferta;
    public int Ocupacao { get; private set; } = ocupacao;
    public int Fila { get; private set; } = fila;
    public int Faltas { get; private set; } = faltas;

    public void Atualizar(int oferta, int ocupacao, int fila, int faltas)
    {
        Oferta = oferta;
        Ocupacao = ocupacao;
        Fila = fila;
        Faltas = faltas;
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
    public bool Enviado { get; set; }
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
        if (Saldo <= 0) throw new RegraException("Cota municipal esgotada. Consulte a gestão regional.");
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
}
