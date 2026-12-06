namespace Gramb.Domain;

public enum Perfil { Administrador, GestorGramb, GestorGeres, OperadorSms, OperadorCentral, OperadorUe, MedicoRegulador }
public enum Estado { Rascunho, AguardandoAvaliacao, Autorizada, Rejeitada, Retornada, Cancelada, Marcada, Realizada, Faltou }
public enum SituacaoMarcacao { Ativa, Desmarcada, Realizada, Faltou }
public enum Faixa { Verde, Amarelo, Laranja, Vermelho }
public enum Diagnostico { Equilibrio, SobreofertaGerenciada, ParadoxoOperacional, VazioAssistencial }
public enum SituacaoSync { Pendente, Enviado, Falhou }
public enum StatusAgenda { Rascunho, Enviada, Aceita, Devolvida }
public enum SituacaoVaga { Disponivel, Proposta, Cancelada }
public enum TipoAlteracao { Inclusao, Alteracao, Cancelamento }
public enum StatusAlteracao { Pendente, Aprovada, Devolvida }

public sealed class RegraException(string mensagem) : Exception(mensagem);

public static class ReferenciaDemo
{
    public const string Geres = "Geres Demonstração";
    public const string Municipio = "Município Demonstração";
    public const string Unidade = "Unidade Demonstração";
    public const string GeresII = "Geres Demonstração II";
    public const string UnidadeII = "Unidade Demonstração II";
    public const string MunicipioB = "Município Demonstração B";
    public const string MunicipioII = "Município Demonstração II";

    /// <summary>Endereços fictícios das unidades para o comprovante (UC32, RF44).</summary>
    public static readonly IReadOnlyDictionary<string, string> EnderecoDaUnidade = new Dictionary<string, string>
    {
        [Unidade] = "Rua Fictícia das Flores, 100 — Centro (endereço de demonstração)",
        [UnidadeII] = "Avenida Exemplo, 200 — Bairro Modelo (endereço de demonstração)"
    };

    /// <summary>Catálogo territorial fictício (texto, V01): Geres de cada unidade executante (UC15).</summary>
    public static readonly IReadOnlyDictionary<string, string> GeresDaUnidade = new Dictionary<string, string>
    {
        [Unidade] = Geres,
        [UnidadeII] = GeresII
    };

    /// <summary>Catálogo territorial fictício (texto, divergência V01): municípios de cada Geres, usado no UC20 E2.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> MunicipiosPorGeres = new Dictionary<string, string[]>
    {
        [Geres] = [Municipio, MunicipioB],
        [GeresII] = [MunicipioII]
    };
}

/// <summary>UC10/UC14: pessoa com acesso, perfil e vínculo territorial. Usuário inativo não autentica (RF17).</summary>
public sealed record Usuario(Guid Id, string Login, string SenhaHash, Perfil Perfil, string? Territorio)
{
    public string SenhaHash { get; private set; } = SenhaHash;
    public Perfil Perfil { get; private set; } = Perfil;
    public string? Territorio { get; private set; } = Territorio;
    public string Nome { get; private set; } = Login;
    public bool Ativo { get; private set; } = true;

    /// <summary>P-C09: perfis estaduais não exigem vínculo territorial (UC10 A2) [validar V18].</summary>
    public static bool Estadual(Perfil perfil) =>
        perfil is Perfil.GestorGramb or Perfil.Administrador or Perfil.OperadorCentral or Perfil.MedicoRegulador;

    public void Definir(string nome, Perfil perfil, string? territorio)
    {
        if (string.IsNullOrWhiteSpace(nome)) throw new RegraException("Informe o nome do usuário.");
        if (!Estadual(perfil) && string.IsNullOrWhiteSpace(territorio))
            throw new RegraException("Este perfil exige vínculo territorial (Geres, município ou unidade).");
        Nome = nome.Trim();
        Perfil = perfil;
        Territorio = Estadual(perfil) ? null : territorio!.Trim();
    }

    public void TrocarSenha(string hash) => SenhaHash = hash;

    public void Inativar()
    {
        if (!Ativo) throw new RegraException("O usuário já está inativo.");
        Ativo = false;
    }

    public void Reativar()
    {
        if (Ativo) throw new RegraException("O usuário já está ativo.");
        Ativo = true;
    }
}
public sealed record ItemAgendamento(Guid Id, string Nome);
/// <summary>Pessoa atendida (não é ator). Só dados fictícios: CNS e CPF passam pela regra de documento fictício [validar V13].</summary>
public sealed record Paciente(Guid Id, string Codigo, string Nome, string Municipio)
{
    public string? Cns { get; private set; }
    public string? Cpf { get; private set; }

    public void DefinirDocumentos(string? cns, string? cpf)
    {
        cns = Documentos.Normalizar(cns);
        cpf = Documentos.Normalizar(cpf);
        if (cns is null && cpf is null) throw new RegraException("Informe o CNS ou o CPF fictício do paciente.");
        if (cns is not null && !Documentos.CnsFicticio(cns))
            throw new RegraException("CNS fictício: 15 dígitos começando com 000 (nunca use um CNS real).");
        if (cpf is not null && !Documentos.CpfFicticio(cpf))
            throw new RegraException("CPF fictício: 11 dígitos com dígito verificador inválido (nunca use um CPF real).");
        Cns = cns;
        Cpf = cpf;
    }
}

/// <summary>Regras que garantem documento fictício no protótipo acadêmico (nenhum CNS ou CPF real é aceito).</summary>
public static class Documentos
{
    public static string? Normalizar(string? valor)
    {
        var digitos = new string((valor ?? "").Where(char.IsAsciiDigit).ToArray());
        return digitos.Length == 0 ? null : digitos;
    }

    /// <summary>CNS reais começam com 1, 2, 7, 8 ou 9; o prefixo 000 marca o número como fictício.</summary>
    public static bool CnsFicticio(string cns) => cns.Length == 15 && cns.StartsWith("000");

    /// <summary>Um CPF com dígitos verificadores válidos poderia pertencer a alguém; só o inválido é aceito.</summary>
    public static bool CpfFicticio(string cpf) => cpf.Length == 11 && !CpfValido(cpf);

    public static bool CpfValido(string cpf)
    {
        if (cpf.Length != 11 || cpf.Distinct().Count() == 1) return false;
        int Digito(int tamanho)
        {
            var soma = 0;
            for (var i = 0; i < tamanho; i++) soma += (cpf[i] - '0') * (tamanho + 1 - i);
            var resto = soma % 11;
            return resto < 2 ? 0 : 11 - resto;
        }
        return Digito(9) == cpf[9] - '0' && Digito(10) == cpf[10] - '0';
    }
}
/// <summary>
/// Agenda mensal de uma unidade por item (RN12). Ciclo: rascunho → enviada (UC15) → aceita ou devolvida (UC17).
/// As agendas lidas do CMCE pela carga já chegam aceitas (P-C01).
/// </summary>
public sealed record Agenda(Guid Id, Guid ItemId, DateOnly Competencia, string Unidade, string Geres)
{
    public StatusAgenda Status { get; private set; } = StatusAgenda.Aceita;
    public string? Autor { get; private set; }
    public DateTimeOffset? EnviadaEm { get; private set; }
    public string? Motivo { get; private set; }
    public long Version { get; private set; }

    public static Agenda Elaborar(Guid itemId, DateOnly competencia, string unidade, string geres, string autor)
    {
        if (competencia.Day != 1) throw new RegraException("A competência é o mês da agenda (RN12).");
        return new(Guid.NewGuid(), itemId, competencia, unidade, geres) { Status = StatusAgenda.Rascunho, Autor = autor };
    }

    public bool Editavel => Status is StatusAgenda.Rascunho or StatusAgenda.Devolvida;

    /// <summary>UC15 passo 6 (RF26): enviada, com autor, data e hora; não aceita edição livre até o UC16.</summary>
    public void Enviar(string autor, DateTimeOffset agora)
    {
        if (!Editavel) throw new RegraException("Só agenda em rascunho ou devolvida pode ser enviada.");
        (Status, Autor, EnviadaEm, Motivo) = (StatusAgenda.Enviada, autor, agora, null);
        Version++;
    }

    /// <summary>UC17 passo 4.</summary>
    public void Aceitar()
    {
        if (Status != StatusAgenda.Enviada) throw new RegraException("Só agenda enviada pode ser aceita.");
        Status = StatusAgenda.Aceita;
        Version++;
    }

    /// <summary>UC17 A1: devolvida à unidade com motivo obrigatório (RF28).</summary>
    public void Devolver(string motivo)
    {
        if (Status != StatusAgenda.Enviada) throw new RegraException("Só agenda enviada pode ser devolvida.");
        if (string.IsNullOrWhiteSpace(motivo)) throw new RegraException("Informe o motivo da devolução.");
        (Status, Motivo) = (StatusAgenda.Devolvida, motivo.Trim());
        Version++;
    }

    /// <summary>UC16 passo 6 e UC18 E2: toda alteração sinalizada muda a versão, e a Central precisa conferir de novo.</summary>
    public void SinalizarAlteracao() => Version++;
}

/// <summary>UC16/UC18: alteração de agenda pendente de conferência pela Central (RF27, RF29) [validar V05].</summary>
public sealed record AlteracaoAgenda(Guid Id, Guid AgendaId, TipoAlteracao Tipo, Guid? VagaId, DateTimeOffset? HorarioAnterior,
    DateTimeOffset? HorarioNovo, string Motivo, string Autor, DateTimeOffset CriadaEm)
{
    public StatusAlteracao Status { get; private set; }
    public string? MotivoDevolucao { get; private set; }
    public string? DecididaPor { get; private set; }
    public DateTimeOffset? DecididaEm { get; private set; }

    public void Aprovar(string login, DateTimeOffset agora) => Decidir(StatusAlteracao.Aprovada, login, agora, null);

    public void Devolver(string login, DateTimeOffset agora, string motivo)
    {
        if (string.IsNullOrWhiteSpace(motivo)) throw new RegraException("Informe o motivo da devolução.");
        Decidir(StatusAlteracao.Devolvida, login, agora, motivo.Trim());
    }

    private void Decidir(StatusAlteracao status, string login, DateTimeOffset agora, string? motivo)
    {
        if (Status != StatusAlteracao.Pendente) throw new RegraException("A alteração já foi decidida.");
        (Status, DecididaPor, DecididaEm, MotivoDevolucao) = (status, login, agora, motivo);
    }
}
public enum ResultadoCarga { Sucesso, Parcial, Falha }

/// <summary>UC09 e RF23: cada execução de carga com início, fim, resultado, volume e causa da falha.</summary>
public sealed record Carga(Guid Id, DateTimeOffset Instante)
{
    public DateTimeOffset? Fim { get; private set; }
    public ResultadoCarga Resultado { get; private set; }
    public int Volume { get; private set; }
    public int Rejeitados { get; private set; }
    public string? Causa { get; private set; }
    public string Autor { get; private set; } = "Temporizador";
    public bool Manual { get; private set; }

    public static Carga Iniciar(DateTimeOffset agora, string autor, bool manual) =>
        new(Guid.NewGuid(), agora) { Autor = autor, Manual = manual };

    /// <summary>P-C09: registros inválidos isolados não impedem a carga; ela fica "Parcial".</summary>
    public void Concluir(DateTimeOffset agora, int volume, int rejeitados)
    {
        Fim = agora;
        Volume = volume;
        Rejeitados = rejeitados;
        Resultado = rejeitados > 0 ? ResultadoCarga.Parcial : ResultadoCarga.Sucesso;
    }

    /// <summary>UC09 E1/E2: CMCE indisponível ou estrutura inválida; nada é publicado e vale a última carga válida.</summary>
    public void Falhar(DateTimeOffset agora, string causa, int rejeitados = 0)
    {
        Fim = agora;
        Resultado = ResultadoCarga.Falha;
        Causa = causa;
        Rejeitados = rejeitados;
    }
}

/// <summary>UC09 A2/E2: registro inválido isolado de uma carga, listado no relatório de inconsistências.</summary>
public sealed record Inconsistencia(Guid Id, Guid CargaId, string Registro, string Campo, string Descricao);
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

/// <summary>
/// Aviso dentro do sistema (AD12, P-C05) para um perfil e, quando houver, um território: Central (UC15), gestores das
/// Geres (UC22), Gestor GRAMB (UC22 A1), secretaria (UC34). Classe citada no Mestre v1.2 [validar V07].
/// </summary>
public sealed record Notificacao(Guid Id, Perfil Destino, string? Territorio, string Titulo, string Mensagem, DateTimeOffset CriadaEm)
{
    public DateTimeOffset? LidaEm { get; private set; }
    public string? LidaPor { get; private set; }

    public bool ParaSessao(Perfil perfil, string? territorio) => Destino == perfil && (Territorio is null || Territorio == territorio);

    public void Ler(string login, DateTimeOffset agora)
    {
        if (LidaEm is not null) return;
        LidaEm = agora;
        LidaPor = login;
    }
}

public sealed record EntradaFila(Guid Id, Guid SolicitacaoId, Guid ItemId, string Municipio,
    int Prioridade, DateTimeOffset AutorizadaEm, long Ordem)
{
    public bool Ativa { get; set; } = true;
}

/// <summary>AD04: evento para o CMCE gravado na mesma transação. AlvoId é a marcação ou a agenda, conforme a operação.</summary>
public sealed record OutboxSync(Guid Id, Guid AlvoId, string Operacao, DateTimeOffset Inicial)
{
    public DateTimeOffset Proxima { get; set; } = Inicial;
    public int Falhas { get; set; }
    public SituacaoSync Situacao { get; set; }
    public string? UltimoErro { get; set; }

    /// <summary>Arquitetura R02: esgotadas as tentativas automáticas, o Administrador pede o reprocesso manual.</summary>
    public void Reprocessar(DateTimeOffset agora)
    {
        if (Situacao != SituacaoSync.Falhou) throw new RegraException("Só eventos com falha podem ser reprocessados.");
        Situacao = SituacaoSync.Pendente;
        Falhas = 0;
        Proxima = agora;
        UltimoErro = null;
    }
}

public sealed record Vaga(Guid Id, Guid AgendaId, DateTimeOffset Horario)
{
    public bool Ocupada { get; private set; }
    public long Version { get; private set; }
    /// <summary>Proposta na elaboração (UC15), disponível após a conferência (UC17), cancelada por alteração (UC18).</summary>
    public SituacaoVaga Situacao { get; private set; }

    public static Vaga Propor(Guid agendaId, DateTimeOffset horario) => new(Guid.NewGuid(), agendaId, horario) { Situacao = SituacaoVaga.Proposta };

    public bool Livre => Situacao == SituacaoVaga.Disponivel && !Ocupada;

    public void Disponibilizar()
    {
        if (Situacao != SituacaoVaga.Proposta) throw new RegraException("Só vaga proposta pode ser disponibilizada.");
        Situacao = SituacaoVaga.Disponivel;
        Version++;
    }

    /// <summary>UC18: cancelada pela alteração aprovada; se houver paciente, a marcação segue para a realocação (UC34).</summary>
    public void Cancelar()
    {
        if (Situacao == SituacaoVaga.Cancelada) throw new RegraException("A vaga já está cancelada.");
        Situacao = SituacaoVaga.Cancelada;
        Version++;
    }

    public void Ocupar()
    {
        if (Situacao != SituacaoVaga.Disponivel) throw new RegraException("A vaga não está disponível para marcação.");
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
    public int Quantidade { get; private set; } = Quantidade;
    /// <summary>UC19/UC20 A2: distribuição salva como rascunho, sem alterar o saldo oficial até a confirmação.</summary>
    public int? QuantidadeProposta { get; private set; }
    public int Usadas { get; private set; }

    /// <summary>UC19/UC20: confirma a cota. Não pode ficar abaixo do que já foi usado (saldo nunca negativo, RNF13).</summary>
    public void Definir(int quantidade)
    {
        if (quantidade < 0) throw new RegraException("A cota não pode ser negativa.");
        if (quantidade < Usadas)
            throw new RegraException($"A cota de {Municipio ?? Geres} não pode ficar abaixo das {Usadas} vaga(s) já usadas.");
        Quantidade = quantidade;
        QuantidadeProposta = null;
        Version++;
    }

    public void Propor(int quantidade)
    {
        if (quantidade < 0) throw new RegraException("A cota não pode ser negativa.");
        QuantidadeProposta = quantidade;
    }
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
    public const string OrigemMunicipio = "Município";
    public const string OrigemAlteracaoAgenda = "Alteração de agenda";
    public const string OrigemRealocacao = "Realocação";

    public SituacaoMarcacao Situacao { get; set; }
    /// <summary>UC18: vaga cancelada ou alterada com paciente marcado; a Central resolve no UC34 (RN12).</summary>
    public bool AguardandoRealocacao { get; set; }
    /// <summary>UC33 A1: quem originou o encerramento (município, alteração de agenda ou realocação) e o motivo.</summary>
    public string? Origem { get; private set; }
    public string? Motivo { get; private set; }

    public void Encerrar(string origem, string motivo)
    {
        if (Situacao != SituacaoMarcacao.Ativa) throw new RegraException("A marcação não está ativa."); // UC33 E1
        Situacao = SituacaoMarcacao.Desmarcada;
        AguardandoRealocacao = false;
        (Origem, Motivo) = (origem, motivo);
    }
}

public sealed record Solicitacao(Guid Id, Guid PacienteId, Guid ItemId, string Municipio,
    int Prioridade, string Justificativa, string DadosClinicos)
{
    public string Justificativa { get; private set; } = Justificativa;
    public string DadosClinicos { get; private set; } = DadosClinicos;
    public int Prioridade { get; private set; } = Prioridade;
    /// <summary>UC24 passo 3: informação complementar pedida no retorno (texto, sem upload de arquivo) [validar V12].</summary>
    public string? Complemento { get; private set; }
    public Estado Estado { get; private set; } = Estado.Rascunho;
    public string? Motivo { get; private set; }

    /// <summary>UC26 passo 1: o médico regulador confirma ou redefine a prioridade clínica ao autorizar (RN08).</summary>
    public void DefinirPrioridade(int prioridade)
    {
        if (prioridade is < 1 or > 3) throw new RegraException("Selecione uma prioridade de 1 a 3.");
        if (Estado != Estado.AguardandoAvaliacao) throw new RegraException("A prioridade é definida na avaliação.");
        Prioridade = prioridade;
    }

    /// <summary>UC24: corrige os dados (inclusive prioridade e complemento) e devolve à avaliação (RN09, RF35).</summary>
    public HistoricoEstado Reenviar(string justificativa, string dadosClinicos, string autor, DateTimeOffset instante,
        string? complemento = null, int? prioridade = null)
    {
        if (Estado is not (Estado.Retornada or Estado.Rascunho))
            throw new RegraException("Somente rascunhos e solicitações retornadas podem ser enviados.");
        if (string.IsNullOrWhiteSpace(justificativa) || string.IsNullOrWhiteSpace(dadosClinicos))
            throw new RegraException("Preencha a justificativa e os dados clínicos fictícios.");
        complemento = string.IsNullOrWhiteSpace(complemento) ? Complemento : complemento.Trim();
        var novaPrioridade = prioridade ?? Prioridade;
        // UC24 E1: a pendência apontada no retorno não foi resolvida.
        if (Estado == Estado.Retornada && Justificativa == justificativa && DadosClinicos == dadosClinicos &&
            Complemento == complemento && Prioridade == novaPrioridade)
            throw new RegraException("Ajuste o pedido antes de reenviar: a pendência apontada no retorno não foi resolvida.");

        Justificativa = justificativa;
        DadosClinicos = dadosClinicos;
        Complemento = complemento;
        Prioridade = novaPrioridade;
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
