namespace SmartSchool.Application.Features.Master.Import.Contracts;

/// <summary>
/// Hasil impor satu template untuk Kelas, Wali, Siswa, dan Barcode.
/// </summary>
public class ImportMasterResponse
{
    public int TotalRows { get; set; }

    public int SuccessRows { get; set; }

    public int FailedRows { get; set; }

    public int ClassRoomsCreated { get; set; }

    public int GuardiansCreated { get; set; }

    public int StudentsCreated { get; set; }

    public int BarcodeCardsCreated { get; set; }

    public int GuardianAccountsCreated { get; set; }

    public List<ImportMasterRowResult> Results { get; set; } = new();
}

public class ImportMasterRowResult
{
    public int RowNumber { get; set; }

    public bool Success { get; set; }

    public string FullName { get; set; } = string.Empty;

    public string Message { get; set; } = string.Empty;

    public Guid? StudentId { get; set; }

    public string? GuardianCode { get; set; }

    public string? CardNumber { get; set; }
}
