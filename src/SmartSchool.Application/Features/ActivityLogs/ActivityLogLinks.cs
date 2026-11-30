namespace SmartSchool.Application.Features.ActivityLogs;

/// <summary>
/// Pemetaan tipe aktivitas ke halaman CMS terkait.
/// Dipakai FE untuk berpindah halaman saat notifikasi diklik.
/// </summary>
public static class ActivityLogLinks
{
    public static string? For(string type) => type switch
    {
        ActivityLogTypes.StudentCreated => "/admin/students",
        ActivityLogTypes.StudentImported => "/admin/students",
        ActivityLogTypes.AttendanceCreated => "/admin/attendance",
        ActivityLogTypes.AttendanceUpdated => "/admin/attendance",
        ActivityLogTypes.AttendanceClosed => "/admin/attendance",
        ActivityLogTypes.ViolationAdded => "/admin/violations",
        ActivityLogTypes.PointAdjusted => "/admin/violations",
        _ => null
    };
}
