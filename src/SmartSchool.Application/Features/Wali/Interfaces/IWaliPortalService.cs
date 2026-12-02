using SmartSchool.Application.Features.Wali.Contracts;

namespace SmartSchool.Application.Features.Wali.Interfaces;

/// <summary>
/// Data untuk aplikasi wali murid. Selalu dibatasi pada anak milik wali
/// yang sedang login.
/// </summary>
public interface IWaliPortalService
{
    Task<List<WaliChildDto>> GetChildrenAsync();

    Task<WaliHomeResponse> GetHomeAsync(Guid? studentId);

    /// <param name="month">Format yyyy-MM; kosong = bulan berjalan.</param>
    Task<WaliAttendanceResponse> GetAttendanceAsync(
        Guid? studentId,
        string? month);

    Task<WaliPointsResponse> GetPointsAsync(Guid? studentId);
}
