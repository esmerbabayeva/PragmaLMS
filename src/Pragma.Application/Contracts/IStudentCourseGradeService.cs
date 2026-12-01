using Pragma.Application.Common;
using Pragma.Application.DTOs.Student;

namespace Pragma.Application.Contracts;

public interface IStudentCourseGradeService
{
    Task<Result<IReadOnlyList<StudentCourseGradeDto>>> GetMyCourseGradesAsync(Guid studentId, CancellationToken ct = default);
}
