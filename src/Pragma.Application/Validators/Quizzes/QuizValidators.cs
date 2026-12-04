using FluentValidation;
using Pragma.Application.DTOs.Quizzes;
using Pragma.Domain.Enums;

namespace Pragma.Application.Validators.Quizzes;

public class CreateQuizValidator : AbstractValidator<CreateQuizDto>
{
    public CreateQuizValidator()
    {
        RuleFor(x => x.Title)
            .NotEmpty().WithMessage("Quiz başlığı mütləq daxil edilməlidir.")
            .MaximumLength(200).WithMessage("Quiz başlığı 200 simvoldan çox ola bilməz.");

        RuleFor(x => x.PassingScorePercentage)
            .InclusiveBetween(1, 100).WithMessage("Keçid balı 1% ilə 100% arasında olmalıdır.");

        RuleFor(x => x.MaxAttempts)
            .GreaterThanOrEqualTo(0).WithMessage("Maksimum cəhd sayı mənfi ola bilməz (0 = limitsiz).");

        RuleFor(x => x.Questions)
            .NotEmpty().WithMessage("Quiz üçün ən azı 1 sual daxil edilməlidir.");

        RuleForEach(x => x.Questions).ChildRules(q =>
        {
            q.RuleFor(x => x.Text)
                .NotEmpty().WithMessage("Sualın mətni boş ola bilməz.");

            q.RuleFor(x => x.Points)
                .GreaterThan(0).WithMessage("Sualın balı 0-dan böyük olmalıdır.");

            q.When(x => x.Type != QuestionType.OpenText, () =>
            {
                q.RuleFor(x => x.Options)
                    .Must(opts => opts != null && opts.Count >= 2)
                    .WithMessage("Hər sual üçün ən azı 2 cavab variantı olmalıdır.");

                q.RuleFor(x => x.Options)
                    .Must(opts => opts != null && opts.Count(o => o.IsCorrect) >= 1)
                    .WithMessage("Hər sualda ən azı 1 düzgün cavab variantı seçilməlidir.");
            });

            q.When(x => x.Type == QuestionType.OpenText, () =>
            {
                q.RuleFor(x => x.Options)
                    .Must(opts => opts == null || opts.Count == 0)
                    .WithMessage("Açıq sualda cavab variantı olmamalıdır.");

                q.RuleFor(x => x)
                    .Must(x => !string.IsNullOrWhiteSpace(x.SampleAnswer) || !string.IsNullOrWhiteSpace(x.Rubric))
                    .WithMessage("Açıq sual üçün nümunə cavab və ya rubrika daxil edilməlidir.");
            });

            q.RuleFor(x => x.SampleAnswer).MaximumLength(4000);
            q.RuleFor(x => x.Rubric).MaximumLength(4000);
        });
    }
}

public class CreateQuizTemplateValidator : AbstractValidator<CreateQuizTemplateDto>
{
    public CreateQuizTemplateValidator()
    {
        RuleFor(x => x.Title)
            .NotEmpty().WithMessage("Şablon başlığı mütləq daxil edilməlidir.")
            .MaximumLength(250).WithMessage("Şablon başlığı 250 simvoldan çox ola bilməz.");

        RuleFor(x => x.DefaultPassingScorePercentage)
            .InclusiveBetween(1, 100).WithMessage("Keçid balı 1% ilə 100% arasında olmalıdır.");

        RuleFor(x => x.DefaultMaxAttempts)
            .GreaterThan(0).WithMessage("Maksimum cəhd sayı ən azı 1 olmalıdır.");

        RuleFor(x => x.Questions)
            .NotEmpty().WithMessage("Şablon üçün ən azı 1 sual daxil edilməlidir.");

        RuleForEach(x => x.Questions).ChildRules(q =>
        {
            q.RuleFor(x => x.Text)
                .NotEmpty().WithMessage("Sualın mətni boş ola bilməz.");

            q.RuleFor(x => x.Points)
                .GreaterThan(0).WithMessage("Sualın balı 0-dan böyük olmalıdır.");

            q.RuleFor(x => x.Options)
                .Must(opts => opts != null && opts.Count >= 2)
                .WithMessage("Hər sual üçün ən azı 2 cavab variantı olmalıdır.");

            q.RuleFor(x => x.Options)
                .Must(opts => opts != null && opts.Count(o => o.IsCorrect) >= 1)
                .WithMessage("Hər sualda ən azı 1 düzgün cavab variantı seçilməlidir.");
        });
    }
}

public class CreateQuizAssignmentValidator : AbstractValidator<CreateQuizAssignmentDto>
{
    public CreateQuizAssignmentValidator()
    {
        RuleFor(x => x.TemplateId)
            .NotEmpty().WithMessage("Quiz şablonu (TemplateId) mütləq seçilməlidir.");

        RuleFor(x => x)
            .Must(x => (x.CohortId.HasValue && x.CohortId.Value != Guid.Empty)
                    || (x.CourseId.HasValue && x.CourseId.Value != Guid.Empty)
                    || (x.StudentIds != null && x.StudentIds.Any(id => id != Guid.Empty)))
            .WithMessage("Hədəf qrup (CohortId), kurs (CourseId) və ya konkret tələbələr (StudentIds) seçilməlidir.");

        When(x => x.PassingScorePercentage.HasValue, () =>
        {
            RuleFor(x => x.PassingScorePercentage!.Value)
                .InclusiveBetween(1, 100).WithMessage("Keçid balı 1% ilə 100% arasında olmalıdır.");
        });

        When(x => x.MaxAttempts.HasValue, () =>
        {
            RuleFor(x => x.MaxAttempts!.Value)
                .GreaterThanOrEqualTo(0).WithMessage("Maksimum cəhd sayı mənfi ola bilməz (0 = limitsiz).");
        });

        When(x => x.StartDateUtc.HasValue && x.EndDateUtc.HasValue, () =>
        {
            RuleFor(x => x)
                .Must(x => x.EndDateUtc > x.StartDateUtc)
                .WithMessage("İmtahanın bitmə tarixi (Deadline) başlama tarixindən sonra olmalıdır.");
        });
    }
}

public class GradeQuizAttemptValidator : AbstractValidator<GradeQuizAttemptDto>
{
    public GradeQuizAttemptValidator()
    {
        RuleFor(x => x.Answers)
            .NotEmpty().WithMessage("Ən azı bir açıq cavab qiymətləndirilməlidir.")
            .Must(a => a == null || a.Select(g => g.QuestionId).Distinct().Count() == a.Count)
            .WithMessage("Eyni sual iki dəfə qiymətləndirilə bilməz.");

        RuleForEach(x => x.Answers).ChildRules(g =>
        {
            g.RuleFor(x => x.QuestionId).NotEmpty();
            g.RuleFor(x => x.Points).GreaterThanOrEqualTo(0).WithMessage("Bal mənfi ola bilməz.");
            g.RuleFor(x => x.Comment).MaximumLength(2000);
        });
    }
}
