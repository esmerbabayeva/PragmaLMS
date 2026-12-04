using FluentValidation;
using Pragma.Application.DTOs.LessonQa;

namespace Pragma.Application.Validators.LessonQa;

public class CreateLessonQuestionValidator : AbstractValidator<CreateLessonQuestionDto>
{
    public CreateLessonQuestionValidator()
    {
        RuleFor(x => x.Title)
            .NotEmpty().WithMessage("Sualın başlığı boş ola bilməz.")
            .MaximumLength(200).WithMessage("Sualın başlığı ən çox 200 simvol ola bilər.");

        RuleFor(x => x.Content)
            .NotEmpty().WithMessage("Sualın mətni boş ola bilməz.")
            .MaximumLength(2000).WithMessage("Sualın mətni ən çox 2000 simvol ola bilər.");

        RuleFor(x => x.PositionSeconds)
            .GreaterThanOrEqualTo(0)
            .When(x => x.PositionSeconds.HasValue)
            .WithMessage("Video saniyəsi mənfi ola bilməz.");
    }
}

public class CreateLessonAnswerValidator : AbstractValidator<CreateLessonAnswerDto>
{
    public CreateLessonAnswerValidator()
    {
        RuleFor(x => x.Content)
            .NotEmpty().WithMessage("Cavabın mətni boş ola bilməz.")
            .MaximumLength(4000).WithMessage("Cavabın mətni ən çox 4000 simvol ola bilər.");
    }
}
