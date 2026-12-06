using Gramb.Application;
using Gramb.Domain;
using Microsoft.EntityFrameworkCore;

namespace Gramb.Infrastructure;

public sealed class GrambDb(DbContextOptions<GrambDb> options) : DbContext(options), IRepositorio
{
    public IQueryable<T> Consultar<T>() where T : class => Set<T>();
    public void Adicionar<T>(T entidade) where T : class => Set<T>().Add(entidade);
    public void Remover<T>(T entidade) where T : class => Set<T>().Remove(entidade);

    public async Task Transacao(Func<Task> acao, CancellationToken ct)
    {
        if (Database.CurrentTransaction is not null)
        {
            await acao();
            return;
        }
        await using var transacao = await Database.BeginTransactionAsync(ct);
        await acao();
        await transacao.CommitAsync(ct);
    }

    public async Task Salvar(CancellationToken ct)
    {
        try
        {
            await SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new RegraException("O registro foi alterado por outra operação. Atualize a página e tente novamente.");
        }
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        Tabela<Usuario>("usuarios").HasIndex(x => x.Login).IsUnique();
        var paciente = Tabela<Paciente>("pacientes");
        paciente.HasIndex(x => x.Codigo).IsUnique();
        paciente.HasIndex(x => x.Cns).IsUnique();
        paciente.HasIndex(x => x.Cpf).IsUnique();
        Tabela<ItemAgendamento>("itens_agendamento");
        Tabela<Carga>("cargas").HasIndex(x => new { x.Resultado, x.Instante });
        var inconsistencia = Tabela<Inconsistencia>("inconsistencias");
        inconsistencia.HasIndex(x => x.CargaId);
        inconsistencia.HasOne<Carga>().WithMany().HasForeignKey(x => x.CargaId);
        Tabela<Auditoria>("auditoria");

        var agenda = Tabela<Agenda>("agendas");
        agenda.HasIndex(x => new { x.ItemId, x.Competencia, x.Unidade }).IsUnique();
        agenda.Property(x => x.Version).IsConcurrencyToken();
        agenda.HasOne<ItemAgendamento>().WithMany().HasForeignKey(x => x.ItemId);

        var vaga = Tabela<Vaga>("vagas");
        vaga.Property(x => x.Version).IsConcurrencyToken();
        vaga.HasIndex(x => new { x.AgendaId, x.Horario }).IsUnique();
        vaga.HasOne<Agenda>().WithMany().HasForeignKey(x => x.AgendaId);

        var cota = Tabela<Cota>("cotas");
        cota.Ignore(x => x.Saldo);
        cota.ToTable(t => t.HasCheckConstraint("ck_saldo_cota", "\"Usadas\" >= 0 AND \"Quantidade\" >= \"Usadas\""));
        cota.Property(x => x.Version).IsConcurrencyToken();
        cota.HasIndex(x => new { x.ItemId, x.Competencia, x.Geres, x.Municipio }).IsUnique().AreNullsDistinct(false);
        cota.HasOne<ItemAgendamento>().WithMany().HasForeignKey(x => x.ItemId);

        var solicitacao = Tabela<Solicitacao>("solicitacoes");
        solicitacao.Property(x => x.Estado).IsConcurrencyToken();
        solicitacao.HasOne<Paciente>().WithMany().HasForeignKey(x => x.PacienteId);
        solicitacao.HasOne<ItemAgendamento>().WithMany().HasForeignKey(x => x.ItemId);
        Tabela<HistoricoEstado>("historico_estado").HasOne<Solicitacao>().WithMany().HasForeignKey(x => x.SolicitacaoId);

        var fila = Tabela<EntradaFila>("entradas_fila");
        fila.HasIndex(x => x.SolicitacaoId).IsUnique();
        fila.HasIndex(x => new { x.Municipio, x.ItemId, x.Ativa });
        fila.Property(x => x.Ordem).UseIdentityAlwaysColumn();
        fila.HasOne<Solicitacao>().WithMany().HasForeignKey(x => x.SolicitacaoId);
        fila.HasOne<ItemAgendamento>().WithMany().HasForeignKey(x => x.ItemId);

        var marcacao = Tabela<Agendamento>("agendamentos");
        marcacao.Property(x => x.Situacao).IsConcurrencyToken();
        marcacao.HasIndex(x => x.VagaId).IsUnique().HasFilter("\"Situacao\" <> 1");
        marcacao.HasIndex(x => x.SolicitacaoId).IsUnique().HasFilter("\"Situacao\" <> 1");
        marcacao.HasOne<Vaga>().WithMany().HasForeignKey(x => x.VagaId);
        marcacao.HasOne<Solicitacao>().WithMany().HasForeignKey(x => x.SolicitacaoId);
        marcacao.HasOne<Cota>().WithMany().HasForeignKey(x => x.CotaId);
        var atendimento = Tabela<Atendimento>("atendimentos");
        atendimento.HasIndex(x => x.AgendamentoId).IsUnique();
        atendimento.HasOne<Agendamento>().WithMany().HasForeignKey(x => x.AgendamentoId);
        var outbox = Tabela<OutboxSync>("outbox_sync");
        outbox.HasIndex(x => new { x.Situacao, x.Proxima });
        outbox.HasIndex(x => x.AlvoId);

        var alteracao = Tabela<AlteracaoAgenda>("alteracoes_agenda");
        alteracao.HasIndex(x => new { x.AgendaId, x.Status });
        alteracao.HasOne<Agenda>().WithMany().HasForeignKey(x => x.AgendaId);

        var indicador = Tabela<Indicador>("indicadores");
        indicador.HasIndex(x => new { x.ItemId, x.Unidade, x.Geres, x.Competencia }).IsUnique();
        indicador.Property(x => x.Score).HasPrecision(12, 4);

        Tabela<Notificacao>("notificacoes").HasIndex(x => new { x.Destino, x.Territorio, x.CriadaEm });

        var limiar = Tabela<Limiar>("limiares");
        limiar.HasIndex(x => x.Nome).IsUnique();
        limiar.Property(x => x.Valor).HasPrecision(8, 4);

        var alerta = Tabela<Alerta>("alertas");
        alerta.HasIndex(x => new { x.CargaId, x.ItemId, x.Unidade, x.Geres }).IsUnique();
        alerta.HasIndex(x => new { x.Geres, x.CriadoEm });
        alerta.Property(x => x.Score).HasPrecision(12, 4);
        alerta.HasOne<Carga>().WithMany().HasForeignKey(x => x.CargaId);

        Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<T> Tabela<T>(string nome) where T : class =>
            model.Entity<T>().ToTable(nome);
    }
}
