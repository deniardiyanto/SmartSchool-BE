namespace SmartSchool.Application.Features.Dashboard.Contracts;

public class RecentActivityDto
{
    public Guid Id { get; set; }

    /// <summary>
    /// student_created | violation_added
    /// </summary>
    public string Type { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string? Description { get; set; }

    /// <summary>
    /// Waktu kejadian (UTC). Teks "10 menit lalu" dihitung di FE.
    /// </summary>
    public DateTime OccurredAt { get; set; }

    /// <summary>
    /// Null jika pelaku tidak tercatat (CreatedBy kosong).
    /// </summary>
    public string? ActorName { get; set; }

    public string? ActorRole { get; set; }

    /// <summary>
    /// Halaman CMS terkait (mis. /admin/students). Null jika tidak ada.
    /// </summary>
    public string? Link { get; set; }
}
