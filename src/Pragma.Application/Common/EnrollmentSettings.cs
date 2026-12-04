namespace Pragma.Application.Common;

/// <summary>
/// Kurs qeydiyyatı limitləri üçün tənzimləmələr (POCO).
/// </summary>
public class EnrollmentSettings
{
    /// <summary>
    /// Pulsuz (Free) tələbənin eyni anda davam edə biləcəyi maksimum aktiv (tamamlanmamış) kurs sayı.
    /// 0 və ya mənfi olduqda limit tətbiq olunmur.
    /// </summary>
    public int FreeMaxActiveCourses { get; set; } = 2;
}
