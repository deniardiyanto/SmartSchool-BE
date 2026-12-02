namespace SmartSchool.Application.Features.Wali.Contracts;

public class WaliChildDto
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Nis { get; set; } = string.Empty;

    public string ClassName { get; set; } = string.Empty;

    public string? PhotoUrl { get; set; }
}

public class WaliActivityDto
{
    /// <summary>attendance | violation</summary>
    public string Type { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    /// <summary>Waktu kejadian (UTC).</summary>
    public DateTime OccurredAt { get; set; }
}

public class WaliHomeResponse
{
    public string GuardianName { get; set; } = string.Empty;

    /// <summary>Semua anak milik wali (untuk pemilih anak).</summary>
    public List<WaliChildDto> Children { get; set; } = new();

    public WaliChildDto Student { get; set; } = new();

    public WaliAttendanceStatDto Attendance { get; set; } = new();

    public WaliPointStatDto Points { get; set; } = new();

    public WaliKaihStatDto Kaih { get; set; } = new();

    public List<WaliActivityDto> Activities { get; set; } = new();
}

public class WaliAttendanceStatDto
{
    /// <summary>Hari hadir (Hadir + Terlambat) / hari efektif bulan ini, dalam persen.</summary>
    public decimal Percentage { get; set; }

    public int AttendedDays { get; set; }

    public int EffectiveDays { get; set; }
}

public class WaliPointStatDto
{
    /// <summary>Total poin pelanggaran saat ini (makin tinggi makin buruk).</summary>
    public int Current { get; set; }

    public int WarningPoint { get; set; }

    public int CoachingPoint { get; set; }

    /// <summary>active | warning | coaching</summary>
    public string StatusKey { get; set; } = string.Empty;

    public string StatusLabel { get; set; } = string.Empty;
}

public class WaliKaihStatDto
{
    public int FilledDays { get; set; }

    /// <summary>Jumlah hari berjalan pada bulan ini.</summary>
    public int ElapsedDays { get; set; }
}

public class WaliAttendanceDayDto
{
    public DateOnly Date { get; set; }

    /// <summary>1 Hadir, 2 Terlambat, 3 Sakit, 4 Izin, 5 Alpa</summary>
    public int Status { get; set; }

    public string StatusLabel { get; set; } = string.Empty;

    /// <summary>Jam masuk (UTC); null bila tidak ada.</summary>
    public DateTime? CheckInTime { get; set; }

    public string? Notes { get; set; }
}

public class WaliAttendanceResponse
{
    public WaliChildDto Student { get; set; } = new();

    public int Year { get; set; }

    public int Month { get; set; }

    public decimal Percentage { get; set; }

    /// <summary>Hari efektif = tanggal yang punya data presensi pada bulan itu.</summary>
    public int EffectiveDays { get; set; }

    public int Present { get; set; }

    public int Late { get; set; }

    public int Sick { get; set; }

    public int Permission { get; set; }

    public int Absent { get; set; }

    /// <summary>Terbaru lebih dulu.</summary>
    public List<WaliAttendanceDayDto> Days { get; set; } = new();
}

public class WaliPointItemDto
{
    public Guid Id { get; set; }

    public string Reason { get; set; } = string.Empty;

    public string? Description { get; set; }

    /// <summary>Positif = pelanggaran, negatif = koreksi.</summary>
    public int Point { get; set; }

    public DateTime PointDate { get; set; }
}

public class WaliPointsResponse
{
    public WaliChildDto Student { get; set; } = new();

    public WaliPointStatDto Summary { get; set; } = new();

    /// <summary>Terbaru lebih dulu (maksimal 50).</summary>
    public List<WaliPointItemDto> Items { get; set; } = new();
}
