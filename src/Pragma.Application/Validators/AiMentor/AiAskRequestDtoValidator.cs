using FluentValidation;
using Pragma.Application.DTOs.AiMentor;
using Pragma.Application.Services;

namespace Pragma.Application.Validators.AiMentor;

public class AiAskRequestDtoValidator : AbstractValidator<AiAskRequestDto>
{
    public AiAskRequestDtoValidator()
    {
        RuleFor(x => x.Question)
            .NotEmpty().WithMessage("Sual mətni daxil edilməlidir.")
            .Must(q => q == null || q.Trim().Length <= AiMentorService.MaxQuestionLength)
            .WithMessage($"Sual ən çox {AiMentorService.MaxQuestionLength} simvol ola bilər.");

        RuleFor(x => x.History)
            .Must(h => h == null || h.Count <= 20)
            .WithMessage("Söhbət tarixçəsi çox böyükdür.");
    }
}
