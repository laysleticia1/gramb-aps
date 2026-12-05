using FluentValidation;
using Gramb.Application;

namespace Gramb.Api;

public sealed class SolicitacaoValidator : AbstractValidator<SolicitacaoCmd>
{
    public SolicitacaoValidator()
    {
        RuleFor(x => x.PacienteId).NotEmpty().WithMessage("Selecione o paciente.");
        RuleFor(x => x.ItemId).NotEmpty().WithMessage("Selecione a especialidade.");
        RuleFor(x => x.Prioridade).InclusiveBetween(1, 3).WithMessage("Selecione uma prioridade de 1 a 3.");
        RuleFor(x => x.Justificativa).MaximumLength(500);
        RuleFor(x => x.DadosClinicos).MaximumLength(2000);
        When(x => !x.Rascunho, () =>
        {
            RuleFor(x => x.Justificativa).NotEmpty().WithMessage("Informe a justificativa.");
            RuleFor(x => x.DadosClinicos).NotEmpty().WithMessage("Informe os dados clínicos fictícios.");
        });
    }
}

public sealed class MarcacaoValidator : AbstractValidator<MarcacaoCmd>
{
    public MarcacaoValidator()
    {
        RuleFor(x => x.SolicitacaoId).NotEmpty().WithMessage("Selecione uma solicitação da fila.");
        RuleFor(x => x.VagaId).NotEmpty().WithMessage("Selecione uma vaga.");
        RuleFor(x => x.Motivo).MaximumLength(500);
    }
}
