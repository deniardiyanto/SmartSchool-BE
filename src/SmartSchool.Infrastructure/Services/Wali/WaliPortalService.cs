using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SmartSchool.Application.Common.Constants;
using SmartSchool.Application.Common.Exceptions;
using SmartSchool.Application.Common.Interfaces;
using SmartSchool.Application.Features.Wali.Contracts;
using SmartSchool.Application.Features.Wali.Interfaces;
using SmartSchool.Domain.Entities;
using SmartSchool.Domain.Enums;
using SmartSchool.Infrastructure.Persistence.Context;

namespace SmartSchool.Infrastructure.Services.Wali;

public class WaliPortalService : IWaliPortalService
{
    private const int MaxPointItems = 50;

    private readonly SmartSchoolDbContext _context;
    private readonly ICurrentUserService _currentUser;
    private readonly IDateTimeProvider _dateTimeProvider;

    public WaliPortalService(
        SmartSchoolDbContext context,
        ICurrentUserService currentUser,
        IDateTimeProvider dateTimeProvider)
    {
        _context = context;
        _currentUser = currentUser;
        _dateTimeProvider = dateTimeProvider;
    }

    // ===============================
    // Public
    // ===============================

    public async Task<List<WaliChildDto>> GetChildrenAsync()
    {
        var guardian = await GetGuardianAsync();

        return await LoadChildrenAsync(guardian.Id);
    }

    public async Task<WaliHomeResponse> GetHomeAsync(Guid? studentId)
    {
        var guardian = await GetGuardianAsync();
        var children = await LoadChildrenAsync(guardian.Id);
        var child = PickChild(children, studentId);

        var today = DateOnly.FromDateTime(_dateTimeProvider.UtcNow);
        var monthStart = new DateOnly(today.Year, today.Month, 1);

        var attendance = await BuildMonthStatAsync(
            child.Id, monthStart, today);

        var points = await BuildPointStatAsync(child.Id);

        var kaihFilled = await _context.KaihEntries
            .CountAsync(x =>
                !x.IsDeleted &&
                x.StudentId == child.Id &&
                x.EntryDate >= monthStart &&
                x.EntryDate <= today);

        return new WaliHomeResponse
        {
            GuardianName = guardian.FullName,
            Children = children,
            Student = child,
            Attendance = new WaliAttendanceStatDto
            {
                Percentage = attendance.Percentage,
                AttendedDays = attendance.Present + attendance.Late,
                EffectiveDays = attendance.EffectiveDays
            },
            Points = points,
            Kaih = new WaliKaihStatDto
            {
                FilledDays = kaihFilled,
                ElapsedDays = today.Day
            },
            Activities = await GetActivitiesAsync(child.Id)
        };
    }

    public async Task<WaliAttendanceResponse> GetAttendanceAsync(
        Guid? studentId,
        string? month)
    {
        var guardian = await GetGuardianAsync();
        var children = await LoadChildrenAsync(guardian.Id);
        var child = PickChild(children, studentId);

        var today = DateOnly.FromDateTime(_dateTimeProvider.UtcNow);

        var first = today;
        if (!string.IsNullOrWhiteSpace(month))
        {
            if (!DateTime.TryParseExact(
                    month,
                    "yyyy-MM",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var parsed))
            {
                throw new BadRequestException(
                    "Format bulan harus yyyy-MM.");
            }

            first = DateOnly.FromDateTime(parsed);
        }

        var monthStart = new DateOnly(first.Year, first.Month, 1);
        var monthEnd = monthStart.AddMonths(1).AddDays(-1);

        var stat = await BuildMonthStatAsync(
            child.Id, monthStart, monthEnd);

        var rows = await _context.Attendances
            .AsNoTracking()
            .Where(x =>
                !x.IsDeleted &&
                x.StudentId == child.Id &&
                x.AttendanceDate >= monthStart &&
                x.AttendanceDate <= monthEnd)
            .OrderByDescending(x => x.AttendanceDate)
            .Select(x => new
            {
                x.AttendanceDate,
                x.Status,
                x.CheckInTime,
                x.Notes
            })
            .ToListAsync();

        stat.Student = child;
        stat.Year = monthStart.Year;
        stat.Month = monthStart.Month;
        stat.Days = rows
            .Select(x => new WaliAttendanceDayDto
            {
                Date = x.AttendanceDate,
                Status = (int)x.Status,
                StatusLabel = StatusLabel(x.Status),
                CheckInTime = x.CheckInTime,
                Notes = x.Notes
            })
            .ToList();

        return stat;
    }

    public async Task<WaliPointsResponse> GetPointsAsync(Guid? studentId)
    {
        var guardian = await GetGuardianAsync();
        var children = await LoadChildrenAsync(guardian.Id);
        var child = PickChild(children, studentId);

        var items = await _context.AttendancePoints
            .AsNoTracking()
            .Where(x => !x.IsDeleted && x.StudentId == child.Id)
            .OrderByDescending(x => x.PointDate)
            .Take(MaxPointItems)
            .Select(x => new WaliPointItemDto
            {
                Id = x.Id,
                Reason = x.Reason,
                Description = x.Description,
                Point = x.Point,
                PointDate = x.PointDate
            })
            .ToListAsync();

        return new WaliPointsResponse
        {
            Student = child,
            Summary = await BuildPointStatAsync(child.Id),
            Items = items
        };
    }

    // ===============================
    // Helper
    // ===============================

    /// <summary>
    /// Wali ditentukan dari akun yang login lewat relasi Guardian.UserId
    /// (login mobile memakai NIS siswa, lalu resolve Student -> Guardian -> User).
    /// </summary>
    private async Task<Guardian> GetGuardianAsync()
    {
        var userId = _currentUser.UserId
            ?? throw new UnauthorizedException("Sesi tidak valid.");

        var guardian = await _context.Guardians
            .AsNoTracking()
            .FirstOrDefaultAsync(x =>
                x.UserId == userId &&
                !x.IsDeleted &&
                x.IsActive);

        return guardian
            ?? throw new ForbiddenException(
                "Akun ini belum terhubung ke data wali (Guardian.UserId).");
    }

    private async Task<List<WaliChildDto>> LoadChildrenAsync(
        Guid guardianId)
    {
        return await _context.Students
            .AsNoTracking()
            .Where(x =>
                !x.IsDeleted &&
                x.GuardianId == guardianId &&
                x.Status == StudentStatus.Active)
            .OrderBy(x => x.FullName)
            .Select(x => new WaliChildDto
            {
                Id = x.Id,
                Name = x.FullName,
                Nis = x.NIS,
                ClassName = x.ClassRoom.Name,
                PhotoUrl = x.PhotoUrl
            })
            .ToListAsync();
    }

    /// <summary>
    /// studentId kosong = anak pertama; id milik wali lain = 404.
    /// </summary>
    private static WaliChildDto PickChild(
        List<WaliChildDto> children,
        Guid? studentId)
    {
        if (children.Count == 0)
            throw new NotFoundException(
                "Belum ada siswa aktif yang terhubung ke wali ini.");

        if (studentId is null)
            return children[0];

        return children.FirstOrDefault(x => x.Id == studentId)
            ?? throw new NotFoundException("Siswa tidak ditemukan.");
    }

    /// <summary>
    /// Hari efektif = tanggal yang punya data presensi (semua siswa) pada
    /// rentang itu, sama dengan monitoring di dashboard admin.
    /// </summary>
    private async Task<WaliAttendanceResponse> BuildMonthStatAsync(
        Guid studentId,
        DateOnly from,
        DateOnly to)
    {
        var effectiveDays = await _context.Attendances
            .Where(x =>
                !x.IsDeleted &&
                x.AttendanceDate >= from &&
                x.AttendanceDate <= to)
            .Select(x => x.AttendanceDate)
            .Distinct()
            .CountAsync();

        var counts = await _context.Attendances
            .Where(x =>
                !x.IsDeleted &&
                x.StudentId == studentId &&
                x.AttendanceDate >= from &&
                x.AttendanceDate <= to)
            .GroupBy(x => x.Status)
            .Select(g => new { Status = g.Key, Total = g.Count() })
            .ToDictionaryAsync(x => x.Status, x => x.Total);

        var present = counts.GetValueOrDefault(AttendanceStatus.Present);
        var late = counts.GetValueOrDefault(AttendanceStatus.Late);

        return new WaliAttendanceResponse
        {
            EffectiveDays = effectiveDays,
            Present = present,
            Late = late,
            Sick = counts.GetValueOrDefault(AttendanceStatus.Sick),
            Permission = counts.GetValueOrDefault(AttendanceStatus.Permission),
            Absent = counts.GetValueOrDefault(AttendanceStatus.Absent),
            Percentage = effectiveDays == 0
                ? 0
                : Math.Round(
                    (decimal)(present + late) / effectiveDays * 100, 1)
        };
    }

    private async Task<WaliPointStatDto> BuildPointStatAsync(
        Guid studentId)
    {
        var total = await _context.AttendancePoints
            .Where(x => !x.IsDeleted && x.StudentId == studentId)
            .SumAsync(x => (int?)x.Point) ?? 0;

        var threshold = await _context.MonitoringSettings
            .AsNoTracking()
            .Where(x => !x.IsDeleted)
            .Select(x => new { x.WarningPoint, x.CoachingPoint })
            .FirstOrDefaultAsync();

        var warning = threshold?.WarningPoint
            ?? StudentMonitoringConstant.WarningPoint;
        var coaching = threshold?.CoachingPoint
            ?? StudentMonitoringConstant.CoachingPoint;

        var current = Math.Max(0, total);
        var (key, label) = StudentMonitoringHelper.GetStatus(
            current, warning, coaching);

        return new WaliPointStatDto
        {
            Current = current,
            WarningPoint = warning,
            CoachingPoint = coaching,
            StatusKey = key,
            StatusLabel = label
        };
    }

    /// <summary>
    /// Gabungan presensi dan pelanggaran terbaru (maks. 5).
    /// </summary>
    private async Task<List<WaliActivityDto>> GetActivitiesAsync(
        Guid studentId)
    {
        var attendances = await _context.Attendances
            .AsNoTracking()
            .Where(x => !x.IsDeleted && x.StudentId == studentId)
            .OrderByDescending(x => x.AttendanceDate)
            .Take(5)
            .Select(x => new
            {
                x.AttendanceDate,
                x.CheckInTime,
                x.Status
            })
            .ToListAsync();

        var violations = await _context.AttendancePoints
            .AsNoTracking()
            .Where(x =>
                !x.IsDeleted &&
                x.StudentId == studentId &&
                x.Point > 0)
            .OrderByDescending(x => x.PointDate)
            .Take(5)
            .Select(x => new { x.Reason, x.Point, x.PointDate })
            .ToListAsync();

        var items = new List<WaliActivityDto>();

        foreach (var a in attendances)
        {
            items.Add(new WaliActivityDto
            {
                Type = "attendance",
                Title = AttendanceTitle(a.Status),
                Description =
                    $"Presensi tercatat dengan status {StatusLabel(a.Status)}.",
                OccurredAt = a.CheckInTime
                    ?? a.AttendanceDate.ToDateTime(
                        TimeOnly.MinValue,
                        DateTimeKind.Utc)
            });
        }

        foreach (var v in violations)
        {
            items.Add(new WaliActivityDto
            {
                Type = "violation",
                Title = "Pencatatan Poin Pelanggaran",
                Description = $"{v.Reason} sebanyak {v.Point} poin pelanggaran.",
                OccurredAt = v.PointDate
            });
        }

        return items
            .OrderByDescending(x => x.OccurredAt)
            .Take(5)
            .ToList();
    }

    private static string StatusLabel(AttendanceStatus status) => status switch
    {
        AttendanceStatus.Present => "Hadir",
        AttendanceStatus.Late => "Terlambat",
        AttendanceStatus.Sick => "Sakit",
        AttendanceStatus.Permission => "Izin",
        AttendanceStatus.Absent => "Alpa",
        _ => status.ToString()
    };

    private static string AttendanceTitle(AttendanceStatus status) => status switch
    {
        AttendanceStatus.Present => "Kehadiran Tercatat",
        AttendanceStatus.Late => "Terlambat Masuk",
        AttendanceStatus.Sick => "Sakit Tercatat",
        AttendanceStatus.Permission => "Izin Tercatat",
        AttendanceStatus.Absent => "Tidak Hadir",
        _ => "Presensi Tercatat"
    };
}
