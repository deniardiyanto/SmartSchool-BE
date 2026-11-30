namespace SmartSchool.Application.Features.ActivityLogs;

public static class ActivityLogTypes
{
    public const string StudentCreated = "student_created";

    public const string AttendanceCreated = "attendance_created";

    public const string AttendanceUpdated = "attendance_updated";

    public const string ViolationAdded = "violation_added";

    public const string PointAdjusted = "point_adjusted";
    public const string StudentImported = "student_imported";
    public const string AttendanceClosed = "attendance_closed";
}
