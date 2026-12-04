namespace Pragma.Application.Contracts;

public record OpenAnswerGradingRequest(string QuestionText, string? SampleAnswer, string? Rubric, string StudentAnswer, int MaxPoints);

public record OpenAnswerGrade(int Points, string Feedback);

public interface IOpenAnswerGrader
{
    Task<OpenAnswerGrade?> GradeAsync(OpenAnswerGradingRequest request, CancellationToken ct = default);
}
