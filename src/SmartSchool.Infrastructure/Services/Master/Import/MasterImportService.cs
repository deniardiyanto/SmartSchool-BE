// using System.Globalization;
// using ClosedXML.Excel;
// using Microsoft.EntityFrameworkCore;
// using SmartSchool.Application.Common.Interfaces;
// using SmartSchool.Application.Common.Models;
// using SmartSchool.Application.Features.ActivityLogs;
// using SmartSchool.Application.Features.ActivityLogs.Interfaces;
// using SmartSchool.Application.Features.Master.Import.Contracts;
// using SmartSchool.Application.Features.Master.Import.Interfaces;
// using SmartSchool.Domain.Entities;
// using SmartSchool.Domain.Enums;
// using SmartSchool.Infrastructure.Persistence.Context;

// namespace SmartSchool.Infrastructure.Services.Master.Import;

// /// <summary>
// /// Impor satu template untuk Kelas, Wali, Siswa, dan Barcode.
// /// Satu baris Excel = satu siswa. Kelas dan wali dibuat otomatis bila belum ada.
// ///
// /// Kode wali  : G + kode kelas + 2 karakter belakang tahun ajaran + urutan 01, 02, ...
// /// No. kartu  : B + kode kelas + 2 karakter belakang tahun ajaran + urutan 01, 02, ...
// /// Barcode    : NIS siswa.
// ///
// /// Semua-atau-tidak-sama-sekali: bila ada satu baris gagal, tidak ada yang disimpan.
// /// </summary>
// public class MasterImportService : IMasterImportService
// {
//     // Urutan kolom template (1-based)
//     private const int ColClassCode = 1;
//     private const int ColClassName = 2;
//     private const int ColGrade = 3;
//     private const int ColAcademicYear = 4;
//     private const int ColClassDescription = 5;

//     private const int ColGuardianName = 6;
//     private const int ColGuardianPhone = 7;
//     private const int ColGuardianRelationship = 8;
//     private const int ColGuardianEmail = 9;
//     private const int ColGuardianOccupation = 10;
//     private const int ColGuardianAddress = 11;

//     private const int ColNis = 12;
//     private const int ColNisn = 13;
//     private const int ColStudentName = 14;
//     private const int ColGender = 15;
//     private const int ColBirthPlace = 16;
//     private const int ColBirthDate = 17;
//     private const int ColStudentAddress = 18;
//     private const int ColStatus = 19;
//     private const int ColEnrollmentDate = 20;

//     private const int LastColumn = ColEnrollmentDate;

//     private static readonly string[] DateFormats =
//     {
//         "yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "d-M-yyyy"
//     };

//     private readonly SmartSchoolDbContext _context;
//     private readonly IDateTimeProvider _dateTimeProvider;
//     private readonly ICurrentUserService _currentUser;
//     private readonly IActivityLogService _activityLog;

//     public MasterImportService(
//         SmartSchoolDbContext context,
//         IDateTimeProvider dateTimeProvider,
//         ICurrentUserService currentUser,
//         IActivityLogService activityLog)
//     {
//         _context = context;
//         _dateTimeProvider = dateTimeProvider;
//         _currentUser = currentUser;
//         _activityLog = activityLog;
//     }

//     private sealed class Row
//     {
//         public int RowNumber;

//         public string ClassCode = "";
//         public string ClassName = "";
//         public int Grade;
//         public string AcademicYear = "";
//         public string? ClassDescription;

//         public string GuardianName = "";
//         public string GuardianPhone = "";
//         public GuardianRelationship Relationship;
//         public string? GuardianEmail;
//         public string? GuardianOccupation;
//         public string? GuardianAddress;

//         public string Nis = "";
//         public string? Nisn;
//         public string StudentName = "";
//         public Gender Gender;
//         public string? BirthPlace;
//         public DateTime BirthDate;
//         public string? StudentAddress;
//         public StudentStatus Status;
//         public DateTime EnrollmentDate;
//     }

//     public async Task<ImportMasterResponse> ImportAsync(
//         FileUpload file,
//         CancellationToken cancellationToken = default)
//     {
//         ValidateFile(file);

//         var response = new ImportMasterResponse();

//         using var workbook = new XLWorkbook(file.Content);

//         var worksheet = workbook.Worksheets.FirstOrDefault()
//             ?? throw new InvalidOperationException(
//                 "Excel worksheet tidak ditemukan.");

//         var lastRow = worksheet.LastRowUsed()?.RowNumber() ?? 1;

//         // -----------------------------------------------------------------
//         // 1. Baca & validasi bentuk tiap baris (belum menyentuh database)
//         // -----------------------------------------------------------------

//         var rows = new List<Row>();
//         var seenNis = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
//         var seenNisn = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

//         for (var r = 2; r <= lastRow; r++)
//         {
//             var xlRow = worksheet.Row(r);

//             if (xlRow.IsEmpty() || IsBlankRow(xlRow))
//             {
//                 continue;
//             }

//             response.TotalRows++;

//             var result = new ImportMasterRowResult
//             {
//                 RowNumber = r,
//                 FullName = GetString(xlRow.Cell(ColStudentName))
//             };

//             var parsed = ParseRow(xlRow, r, out var error);

//             if (parsed == null)
//             {
//                 Fail(response, result, error!);
//                 continue;
//             }

//             if (!seenNis.Add(parsed.Nis))
//             {
//                 Fail(response, result,
//                     $"NIS '{parsed.Nis}' muncul lebih dari sekali di file.");
//                 continue;
//             }

//             if (!string.IsNullOrWhiteSpace(parsed.Nisn)
//                 && !seenNisn.Add(parsed.Nisn))
//             {
//                 Fail(response, result,
//                     $"NISN '{parsed.Nisn}' muncul lebih dari sekali di file.");
//                 continue;
//             }

//             rows.Add(parsed);
//         }

//         if (response.TotalRows == 0)
//         {
//             throw new InvalidOperationException(
//                 "File tidak berisi data. Isi minimal satu baris di bawah header.");
//         }

//         // -----------------------------------------------------------------
//         // 2. Cek terhadap database
//         // -----------------------------------------------------------------

//         var nisList = rows.Select(x => x.Nis).ToList();
//         var nisnList = rows
//             .Where(x => !string.IsNullOrWhiteSpace(x.Nisn))
//             .Select(x => x.Nisn!)
//             .ToList();

//         var existingNis = (await _context.Students
//                 .IgnoreQueryFilters()
//                 .Where(x => nisList.Contains(x.NIS))
//                 .Select(x => x.NIS)
//                 .ToListAsync(cancellationToken))
//             .ToHashSet(StringComparer.OrdinalIgnoreCase);

//         var existingNisn = (await _context.Students
//                 .IgnoreQueryFilters()
//                 .Where(x => x.NISN != null && nisnList.Contains(x.NISN))
//                 .Select(x => x.NISN!)
//                 .ToListAsync(cancellationToken))
//             .ToHashSet(StringComparer.OrdinalIgnoreCase);

//         var existingBarcodeValues = (await _context.BarcodeCards
//                 .IgnoreQueryFilters()
//                 .Where(x => nisList.Contains(x.BarcodeValue))
//                 .Select(x => x.BarcodeValue)
//                 .ToListAsync(cancellationToken))
//             .ToHashSet(StringComparer.OrdinalIgnoreCase);

//         var validRows = new List<Row>();

//         foreach (var row in rows)
//         {
//             string? message = null;

//             if (existingNis.Contains(row.Nis))
//             {
//                 message = $"NIS '{row.Nis}' sudah terdaftar.";
//             }
//             else if (!string.IsNullOrWhiteSpace(row.Nisn)
//                      && existingNisn.Contains(row.Nisn))
//             {
//                 message = $"NISN '{row.Nisn}' sudah terdaftar.";
//             }
//             else if (existingBarcodeValues.Contains(row.Nis))
//             {
//                 message = $"Barcode '{row.Nis}' sudah dipakai kartu lain.";
//             }

//             if (message != null)
//             {
//                 Fail(response, new ImportMasterRowResult
//                 {
//                     RowNumber = row.RowNumber,
//                     FullName = row.StudentName
//                 }, message);
//                 continue;
//             }

//             validRows.Add(row);
//         }

//         if (response.FailedRows > 0)
//         {
//             return response;
//         }

//         // -----------------------------------------------------------------
//         // 3. Siapkan kelas & wali yang sudah ada
//         // -----------------------------------------------------------------

//         var classRooms = (await _context.ClassRooms
//                 .Where(x => !x.IsDeleted)
//                 .ToListAsync(cancellationToken))
//             .GroupBy(x => ClassKey(x.Code, x.AcademicYear))
//             .ToDictionary(x => x.Key, x => x.First());

//         var guardiansByPhone = new Dictionary<string, Guardian>();

//         var existingGuardians = await _context.Guardians
//             .Where(x => !x.IsDeleted)
//             .ToListAsync(cancellationToken);

//         foreach (var g in existingGuardians)
//         {
//             var key = NormalizePhone(g.PhoneNumber);

//             if (key.Length > 0)
//             {
//                 guardiansByPhone.TryAdd(key, g);
//             }
//         }

//         var usedGuardianCodes = (await _context.Guardians
//                 .IgnoreQueryFilters()
//                 .Select(x => x.GuardianCode)
//                 .ToListAsync(cancellationToken))
//             .ToHashSet(StringComparer.OrdinalIgnoreCase);

//         var usedCardNumbers = (await _context.BarcodeCards
//                 .IgnoreQueryFilters()
//                 .Select(x => x.CardNumber)
//                 .ToListAsync(cancellationToken))
//             .ToHashSet(StringComparer.OrdinalIgnoreCase);

//         var guardianCounters = new Dictionary<string, int>();
//         var cardCounters = new Dictionary<string, int>();

//         var now = _dateTimeProvider.UtcNow;
//         var userId = _currentUser.UserId;

//         var newClassRooms = new List<ClassRoom>();
//         var newGuardians = new List<Guardian>();
//         var newStudents = new List<Student>();
//         var newCards = new List<BarcodeCard>();
//         var okResults = new List<ImportMasterRowResult>();

//         // -----------------------------------------------------------------
//         // 4. Bentuk entitas (urut sesuai baris di file)
//         // -----------------------------------------------------------------

//         foreach (var row in validRows)
//         {
//             var result = new ImportMasterRowResult
//             {
//                 RowNumber = row.RowNumber,
//                 FullName = row.StudentName
//             };

//             // Kelas
//             var classKey = ClassKey(row.ClassCode, row.AcademicYear);

//             if (!classRooms.TryGetValue(classKey, out var classRoom))
//             {
//                 classRoom = new ClassRoom
//                 {
//                     Id = Guid.NewGuid(),
//                     Code = row.ClassCode,
//                     Name = row.ClassName.Length > 0 ? row.ClassName : row.ClassCode,
//                     Grade = row.Grade,
//                     AcademicYear = row.AcademicYear,
//                     Description = row.ClassDescription,
//                     IsActive = true,
//                     IsDeleted = false,
//                     CreatedAt = now,
//                     CreatedBy = userId
//                 };

//                 classRooms[classKey] = classRoom;
//                 newClassRooms.Add(classRoom);
//             }

//             var suffix = Suffix(row.ClassCode, row.AcademicYear);

//             // Wali (satu nomor HP = satu wali; kakak-adik berbagi wali)
//             var phoneKey = NormalizePhone(row.GuardianPhone);

//             if (!guardiansByPhone.TryGetValue(phoneKey, out var guardian))
//             {
//                 var code = NextCode("G", suffix, guardianCounters, usedGuardianCodes);

//                 guardian = new Guardian
//                 {
//                     Id = Guid.NewGuid(),
//                     GuardianCode = code,
//                     FullName = row.GuardianName,
//                     PhoneNumber = phoneKey,
//                     Email = row.GuardianEmail,
//                     Address = row.GuardianAddress,
//                     Relationship = row.Relationship,
//                     Occupation = row.GuardianOccupation,
//                     IsActive = true,
//                     IsDeleted = false,
//                     CreatedAt = now,
//                     CreatedBy = userId
//                 };

//                 guardiansByPhone[phoneKey] = guardian;
//                 newGuardians.Add(guardian);
//             }

//             // Siswa
//             var student = new Student
//             {
//                 Id = Guid.NewGuid(),
//                 NIS = row.Nis,
//                 NISN = row.Nisn,
//                 FullName = row.StudentName,
//                 Gender = row.Gender,
//                 BirthPlace = row.BirthPlace,
//                 BirthDate = row.BirthDate,
//                 Address = row.StudentAddress,
//                 ClassRoomId = classRoom.Id,
//                 GuardianId = guardian.Id,
//                 Status = row.Status,
//                 EnrollmentDate = row.EnrollmentDate,
//                 IsActive = true,
//                 IsDeleted = false,
//                 CreatedAt = now,
//                 CreatedBy = userId
//             };

//             newStudents.Add(student);

//             // Barcode: nomor kartu otomatis, nilai barcode = NIS
//             var cardNumber = NextCode("B", suffix, cardCounters, usedCardNumbers);

//             newCards.Add(new BarcodeCard
//             {
//                 Id = Guid.NewGuid(),
//                 StudentId = student.Id,
//                 CardNumber = cardNumber,
//                 BarcodeValue = row.Nis,
//                 IssuedDate = now,
//                 IsActive = true,
//                 IsDeleted = false,
//                 CreatedAt = now,
//                 CreatedBy = userId
//             });

//             result.Success = true;
//             result.Message = "Berhasil";
//             result.StudentId = student.Id;
//             result.GuardianCode = guardian.GuardianCode;
//             result.CardNumber = cardNumber;
//             okResults.Add(result);
//         }

//         // -----------------------------------------------------------------
//         // 5. Simpan sekali (satu transaksi SaveChanges)
//         // -----------------------------------------------------------------

//         // Kelas & wali ditambahkan lebih dulu; EF mengurutkan insert berdasar relasi.
//         _context.ClassRooms.AddRange(newClassRooms);
//         _context.Guardians.AddRange(newGuardians);
//         _context.Students.AddRange(newStudents);
//         _context.BarcodeCards.AddRange(newCards);

//         _activityLog.Record(
//             ActivityLogTypes.StudentImported,
//             "Data master diimpor",
//             $"{newStudents.Count} siswa, {newClassRooms.Count} kelas baru, " +
//             $"{newGuardians.Count} wali baru, {newCards.Count} kartu barcode");

//         await _context.SaveChangesAsync(cancellationToken);

//         response.SuccessRows = okResults.Count;
//         response.ClassRoomsCreated = newClassRooms.Count;
//         response.GuardiansCreated = newGuardians.Count;
//         response.StudentsCreated = newStudents.Count;
//         response.BarcodeCardsCreated = newCards.Count;
//         response.Results = okResults;

//         return response;
//     }

//     // =====================================================================
//     // Parsing satu baris
//     // =====================================================================

//     private static Row? ParseRow(IXLRow xlRow, int rowNumber, out string? error)
//     {
//         error = null;

//         var row = new Row { RowNumber = rowNumber };

//         row.ClassCode = GetString(xlRow.Cell(ColClassCode)).ToUpperInvariant();
//         row.AcademicYear = GetString(xlRow.Cell(ColAcademicYear));

//         if (row.ClassCode.Length == 0)
//         {
//             error = "Kode Kelas wajib diisi.";
//             return null;
//         }

//         if (row.AcademicYear.Length < 2)
//         {
//             error = "Tahun Ajaran wajib diisi (contoh 2026/2027).";
//             return null;
//         }

//         row.ClassName = GetString(xlRow.Cell(ColClassName));

//         var gradeText = GetString(xlRow.Cell(ColGrade));

//         if (gradeText.Length > 0)
//         {
//             if (!int.TryParse(gradeText, NumberStyles.Integer,
//                     CultureInfo.InvariantCulture, out var grade))
//             {
//                 error = $"Tingkat '{gradeText}' harus berupa angka.";
//                 return null;
//             }

//             row.Grade = grade;
//         }

//         row.ClassDescription = NullIfEmpty(GetString(xlRow.Cell(ColClassDescription)));

//         row.GuardianName = GetString(xlRow.Cell(ColGuardianName));
//         row.GuardianPhone = GetString(xlRow.Cell(ColGuardianPhone));

//         if (row.GuardianName.Length == 0)
//         {
//             error = "Nama Wali wajib diisi.";
//             return null;
//         }

//         if (NormalizePhone(row.GuardianPhone).Length < 8)
//         {
//             error = "No HP Wali wajib diisi dan valid.";
//             return null;
//         }

//         var relationshipText = GetString(xlRow.Cell(ColGuardianRelationship));

//         if (!TryParseRelationship(relationshipText, out var relationship))
//         {
//             error = $"Hubungan '{relationshipText}' tidak valid. " +
//                     "Gunakan Ayah, Ibu, atau Wali.";
//             return null;
//         }

//         row.Relationship = relationship;
//         row.GuardianEmail = NullIfEmpty(GetString(xlRow.Cell(ColGuardianEmail)));
//         row.GuardianOccupation = NullIfEmpty(GetString(xlRow.Cell(ColGuardianOccupation)));
//         row.GuardianAddress = NullIfEmpty(GetString(xlRow.Cell(ColGuardianAddress)));

//         row.Nis = GetString(xlRow.Cell(ColNis));
//         row.StudentName = GetString(xlRow.Cell(ColStudentName));

//         if (row.Nis.Length == 0)
//         {
//             error = "NIS wajib diisi.";
//             return null;
//         }

//         if (row.StudentName.Length == 0)
//         {
//             error = "Nama Siswa wajib diisi.";
//             return null;
//         }

//         row.Nisn = NullIfEmpty(GetString(xlRow.Cell(ColNisn)));

//         var genderText = GetString(xlRow.Cell(ColGender));

//         if (!TryParseGender(genderText, out var gender))
//         {
//             error = $"Jenis Kelamin '{genderText}' tidak valid. " +
//                     "Gunakan Laki-laki atau Perempuan.";
//             return null;
//         }

//         row.Gender = gender;
//         row.BirthPlace = NullIfEmpty(GetString(xlRow.Cell(ColBirthPlace)));

//         if (!TryGetDate(xlRow.Cell(ColBirthDate), out var birthDate))
//         {
//             error = "Tanggal Lahir wajib diisi (contoh 2012-05-17).";
//             return null;
//         }

//         row.BirthDate = birthDate;
//         row.StudentAddress = NullIfEmpty(GetString(xlRow.Cell(ColStudentAddress)));

//         var statusText = GetString(xlRow.Cell(ColStatus));

//         if (statusText.Length == 0)
//         {
//             row.Status = StudentStatus.Active;
//         }
//         else if (!TryParseStudentStatus(statusText, out var status))
//         {
//             error = $"Status '{statusText}' tidak valid. Gunakan Aktif atau Tidak Aktif.";
//             return null;
//         }
//         else
//         {
//             row.Status = status;
//         }

//         var enrollmentCell = xlRow.Cell(ColEnrollmentDate);

//         if (enrollmentCell.IsEmpty())
//         {
//             row.EnrollmentDate = DateTime.SpecifyKind(
//                 DateTime.UtcNow.Date, DateTimeKind.Utc);
//         }
//         else if (!TryGetDate(enrollmentCell, out var enrollment))
//         {
//             error = "Tanggal Masuk tidak valid (contoh 2026-07-15).";
//             return null;
//         }
//         else
//         {
//             row.EnrollmentDate = enrollment;
//         }

//         return row;
//     }

//     // =====================================================================
//     // Kode otomatis
//     // =====================================================================

//     /// <summary>
//     /// [kode kelas tanpa spasi][2 karakter belakang tahun ajaran].
//     /// Untuk "2026/2027" hasilnya "27".
//     /// </summary>
//     private static string Suffix(string classCode, string academicYear)
//     {
//         var code = new string(classCode
//             .Where(c => !char.IsWhiteSpace(c))
//             .ToArray())
//             .ToUpperInvariant();

//         var year = academicYear.Trim();
//         var yy = year.Length <= 2 ? year : year[^2..];

//         return code + yy;
//     }

//     /// <summary>
//     /// Hasilkan kode berikutnya: prefix + suffix + urutan 2 digit (01, 02, ...).
//     /// Urutan dilanjutkan dari kode yang sudah ada di database / file ini
//     /// dan dilewati bila bentrok.
//     /// </summary>
//     private static string NextCode(
//         string prefix,
//         string suffix,
//         Dictionary<string, int> counters,
//         HashSet<string> used)
//     {
//         var stem = prefix + suffix;

//         counters.TryGetValue(stem, out var n);

//         string code;

//         do
//         {
//             n++;
//             code = stem + n.ToString("D2", CultureInfo.InvariantCulture);
//         }
//         while (used.Contains(code));

//         counters[stem] = n;
//         used.Add(code);

//         return code;
//     }

//     // =====================================================================
//     // Helper
//     // =====================================================================

//     private static string ClassKey(string code, string academicYear)
//         => $"{code.Trim().ToUpperInvariant()}|{academicYear.Trim().ToUpperInvariant()}";

//     /// <summary>
//     /// Hanya angka; awalan +62 / 62 / 8 diseragamkan menjadi 08...
//     /// (Excel sering membuang angka 0 di depan).
//     /// </summary>
//     private static string NormalizePhone(string value)
//     {
//         var digits = new string((value ?? string.Empty)
//             .Where(char.IsDigit)
//             .ToArray());

//         if (digits.Length == 0)
//         {
//             return string.Empty;
//         }

//         if (digits.StartsWith("62"))
//         {
//             return "0" + digits[2..];
//         }

//         if (digits.StartsWith("8"))
//         {
//             return "0" + digits;
//         }

//         return digits;
//     }

//     private static string? NullIfEmpty(string value)
//         => string.IsNullOrWhiteSpace(value) ? null : value;

//     private static bool IsBlankRow(IXLRow row)
//     {
//         for (var c = 1; c <= LastColumn; c++)
//         {
//             if (!string.IsNullOrWhiteSpace(row.Cell(c).GetString()))
//             {
//                 return false;
//             }
//         }

//         return true;
//     }

//     private static string GetString(IXLCell cell) => cell.GetString().Trim();

//     private static void Fail(
//         ImportMasterResponse response,
//         ImportMasterRowResult result,
//         string message)
//     {
//         result.Success = false;
//         result.Message = message;

//         response.FailedRows++;
//         response.Results.Add(result);
//     }

//     private static bool TryParseGender(string value, out Gender gender)
//     {
//         gender = default;

//         switch (value.Trim().ToLowerInvariant())
//         {
//             case "l":
//             case "laki-laki":
//             case "laki":
//             case "pria":
//             case "male":
//                 gender = Gender.Male;
//                 return true;

//             case "p":
//             case "perempuan":
//             case "wanita":
//             case "female":
//                 gender = Gender.Female;
//                 return true;

//             default:
//                 return false;
//         }
//     }

//     private static bool TryParseStudentStatus(string value, out StudentStatus status)
//     {
//         status = default;

//         switch (value.Trim().ToLowerInvariant())
//         {
//             case "aktif":
//             case "active":
//                 status = StudentStatus.Active;
//                 return true;

//             case "tidak aktif":
//             case "inactive":
//                 status = StudentStatus.Inactive;
//                 return true;

//             default:
//                 return false;
//         }
//     }

//     private static bool TryParseRelationship(
//         string value,
//         out GuardianRelationship relationship)
//     {
//         relationship = GuardianRelationship.Guardian;

//         switch (value.Trim().ToLowerInvariant())
//         {
//             case "":
//             case "wali":
//             case "guardian":
//                 relationship = GuardianRelationship.Guardian;
//                 return true;

//             case "ayah":
//             case "bapak":
//             case "father":
//                 relationship = GuardianRelationship.Father;
//                 return true;

//             case "ibu":
//             case "mother":
//                 relationship = GuardianRelationship.Mother;
//                 return true;

//             default:
//                 return false;
//         }
//     }

//     private static bool TryGetDate(IXLCell cell, out DateTime value)
//     {
//         value = default;

//         if (cell.IsEmpty())
//         {
//             return false;
//         }

//         if (cell.TryGetValue<DateTime>(out var date))
//         {
//             value = DateTime.SpecifyKind(date.Date, DateTimeKind.Utc);
//             return true;
//         }

//         var text = cell.GetString().Trim();

//         if (text.Length == 0)
//         {
//             return false;
//         }

//         if (DateTime.TryParseExact(
//                 text,
//                 DateFormats,
//                 CultureInfo.InvariantCulture,
//                 DateTimeStyles.None,
//                 out date)
//             || DateTime.TryParse(
//                 text,
//                 CultureInfo.InvariantCulture,
//                 DateTimeStyles.None,
//                 out date))
//         {
//             value = DateTime.SpecifyKind(date.Date, DateTimeKind.Utc);
//             return true;
//         }

//         return false;
//     }

//     private static void ValidateFile(FileUpload file)
//     {
//         if (file == null)
//         {
//             throw new ArgumentNullException(nameof(file), "File Excel wajib diupload.");
//         }

//         if (file.Content == null || file.Content == Stream.Null)
//         {
//             throw new InvalidOperationException("Content file tidak tersedia.");
//         }

//         if (file.Content.Length == 0)
//         {
//             throw new InvalidOperationException("File Excel kosong.");
//         }

//         if (!string.Equals(
//                 Path.GetExtension(file.FileName),
//                 ".xlsx",
//                 StringComparison.OrdinalIgnoreCase))
//         {
//             throw new InvalidOperationException("File harus berformat .xlsx.");
//         }
//     }
// }

using System.Globalization;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using SmartSchool.Application.Common.Interfaces;
using SmartSchool.Application.Common.Models;
using SmartSchool.Application.Features.ActivityLogs;
using SmartSchool.Application.Features.ActivityLogs.Interfaces;
using SmartSchool.Application.Features.Master.Import.Contracts;
using SmartSchool.Application.Features.Master.Import.Interfaces;
using SmartSchool.Domain.Entities;
using SmartSchool.Domain.Enums;
using SmartSchool.Infrastructure.Persistence.Context;

namespace SmartSchool.Infrastructure.Services.Master.Import;

/// <summary>
/// Impor satu template untuk Kelas, Wali, Siswa, dan Barcode.
/// Satu baris Excel = satu siswa. Kelas dan wali dibuat otomatis bila belum ada.
///
/// Kode wali  : G + kode kelas + 2 karakter belakang tahun ajaran + urutan 01, 02, ...
/// No. kartu  : B + kode kelas + 2 karakter belakang tahun ajaran + urutan 01, 02, ...
/// Barcode    : NIS siswa.
///
/// Semua-atau-tidak-sama-sekali: bila ada satu baris gagal, tidak ada yang disimpan.
/// </summary>
public class MasterImportService : IMasterImportService
{
    // Urutan kolom template (1-based)
    private const int ColClassCode = 1;
    private const int ColClassName = 2;
    private const int ColGrade = 3;
    private const int ColAcademicYear = 4;
    private const int ColClassDescription = 5;

    private const int ColGuardianName = 6;
    private const int ColGuardianPhone = 7;
    private const int ColGuardianRelationship = 8;
    private const int ColGuardianEmail = 9;
    private const int ColGuardianOccupation = 10;
    private const int ColGuardianAddress = 11;

    private const int ColNis = 12;
    private const int ColNisn = 13;
    private const int ColStudentName = 14;
    private const int ColGender = 15;
    private const int ColBirthPlace = 16;
    private const int ColBirthDate = 17;
    private const int ColStudentAddress = 18;
    private const int ColStatus = 19;
    private const int ColEnrollmentDate = 20;

    private const int LastColumn = ColEnrollmentDate;

    private static readonly string[] DateFormats =
    {
        "yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "d-M-yyyy"
    };

    private readonly SmartSchoolDbContext _context;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly ICurrentUserService _currentUser;
    private readonly IActivityLogService _activityLog;
    private readonly IPasswordHasher _passwordHasher;

    /// <summary>
    /// Password awal akun wali hasil impor. Minta wali menggantinya, atau ubah nilai ini.
    /// Login mobile: username = NIS anak, password = nilai ini.
    /// </summary>
    private const string DefaultGuardianPassword = "Admin123!";

    public MasterImportService(
        SmartSchoolDbContext context,
        IDateTimeProvider dateTimeProvider,
        ICurrentUserService currentUser,
        IActivityLogService activityLog,
        IPasswordHasher passwordHasher)
    {
        _context = context;
        _dateTimeProvider = dateTimeProvider;
        _currentUser = currentUser;
        _activityLog = activityLog;
        _passwordHasher = passwordHasher;
    }

    private sealed class Row
    {
        public int RowNumber;

        public string ClassCode = "";
        public string ClassName = "";
        public int Grade;
        public string AcademicYear = "";
        public string? ClassDescription;

        public string GuardianName = "";
        public string GuardianPhone = "";
        public GuardianRelationship Relationship;
        public string? GuardianEmail;
        public string? GuardianOccupation;
        public string? GuardianAddress;

        public string Nis = "";
        public string? Nisn;
        public string StudentName = "";
        public Gender Gender;
        public string? BirthPlace;
        public DateTime BirthDate;
        public string? StudentAddress;
        public StudentStatus Status;
        public DateTime EnrollmentDate;
    }

    public async Task<ImportMasterResponse> ImportAsync(
        FileUpload file,
        CancellationToken cancellationToken = default)
    {
        ValidateFile(file);

        var response = new ImportMasterResponse();

        using var workbook = new XLWorkbook(file.Content);

        var worksheet = workbook.Worksheets.FirstOrDefault()
            ?? throw new InvalidOperationException(
                "Excel worksheet tidak ditemukan.");

        var lastRow = worksheet.LastRowUsed()?.RowNumber() ?? 1;

        // -----------------------------------------------------------------
        // 1. Baca & validasi bentuk tiap baris (belum menyentuh database)
        // -----------------------------------------------------------------

        var rows = new List<Row>();
        var seenNis = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenNisn = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var r = 2; r <= lastRow; r++)
        {
            var xlRow = worksheet.Row(r);

            if (xlRow.IsEmpty() || IsBlankRow(xlRow))
            {
                continue;
            }

            response.TotalRows++;

            var result = new ImportMasterRowResult
            {
                RowNumber = r,
                FullName = GetString(xlRow.Cell(ColStudentName))
            };

            var parsed = ParseRow(xlRow, r, out var error);

            if (parsed == null)
            {
                Fail(response, result, error!);
                continue;
            }

            if (!seenNis.Add(parsed.Nis))
            {
                Fail(response, result,
                    $"NIS '{parsed.Nis}' muncul lebih dari sekali di file.");
                continue;
            }

            if (!string.IsNullOrWhiteSpace(parsed.Nisn)
                && !seenNisn.Add(parsed.Nisn))
            {
                Fail(response, result,
                    $"NISN '{parsed.Nisn}' muncul lebih dari sekali di file.");
                continue;
            }

            rows.Add(parsed);
        }

        if (response.TotalRows == 0)
        {
            throw new InvalidOperationException(
                "File tidak berisi data. Isi minimal satu baris di bawah header.");
        }

        // -----------------------------------------------------------------
        // 2. Cek terhadap database
        // -----------------------------------------------------------------

        var nisList = rows.Select(x => x.Nis).ToList();
        var nisnList = rows
            .Where(x => !string.IsNullOrWhiteSpace(x.Nisn))
            .Select(x => x.Nisn!)
            .ToList();

        var existingNis = (await _context.Students
                .IgnoreQueryFilters()
                .Where(x => nisList.Contains(x.NIS))
                .Select(x => x.NIS)
                .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var existingNisn = (await _context.Students
                .IgnoreQueryFilters()
                .Where(x => x.NISN != null && nisnList.Contains(x.NISN))
                .Select(x => x.NISN!)
                .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var existingBarcodeValues = (await _context.BarcodeCards
                .IgnoreQueryFilters()
                .Where(x => nisList.Contains(x.BarcodeValue))
                .Select(x => x.BarcodeValue)
                .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var validRows = new List<Row>();

        foreach (var row in rows)
        {
            string? message = null;

            if (existingNis.Contains(row.Nis))
            {
                message = $"NIS '{row.Nis}' sudah terdaftar.";
            }
            else if (!string.IsNullOrWhiteSpace(row.Nisn)
                     && existingNisn.Contains(row.Nisn))
            {
                message = $"NISN '{row.Nisn}' sudah terdaftar.";
            }
            else if (existingBarcodeValues.Contains(row.Nis))
            {
                message = $"Barcode '{row.Nis}' sudah dipakai kartu lain.";
            }

            if (message != null)
            {
                Fail(response, new ImportMasterRowResult
                {
                    RowNumber = row.RowNumber,
                    FullName = row.StudentName
                }, message);
                continue;
            }

            validRows.Add(row);
        }

        if (response.FailedRows > 0)
        {
            return response;
        }

        // -----------------------------------------------------------------
        // 3. Siapkan kelas & wali yang sudah ada
        // -----------------------------------------------------------------

        var classRooms = (await _context.ClassRooms
                .Where(x => !x.IsDeleted)
                .ToListAsync(cancellationToken))
            .GroupBy(x => ClassKey(x.Code, x.AcademicYear))
            .ToDictionary(x => x.Key, x => x.First());

        var guardiansByPhone = new Dictionary<string, Guardian>();

        var existingGuardians = await _context.Guardians
            .Where(x => !x.IsDeleted)
            .ToListAsync(cancellationToken);

        foreach (var g in existingGuardians)
        {
            var key = NormalizePhone(g.PhoneNumber);

            if (key.Length > 0)
            {
                guardiansByPhone.TryAdd(key, g);
            }
        }

        var usedGuardianCodes = (await _context.Guardians
                .IgnoreQueryFilters()
                .Select(x => x.GuardianCode)
                .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var usedCardNumbers = (await _context.BarcodeCards
                .IgnoreQueryFilters()
                .Select(x => x.CardNumber)
                .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var guardianCounters = new Dictionary<string, int>();
        var cardCounters = new Dictionary<string, int>();

        var now = _dateTimeProvider.UtcNow;
        var userId = _currentUser.UserId;

        var newClassRooms = new List<ClassRoom>();
        var newGuardians = new List<Guardian>();
        var newStudents = new List<Student>();
        var newCards = new List<BarcodeCard>();
        var okResults = new List<ImportMasterRowResult>();
        var touchedGuardians = new List<Guardian>();

        // -----------------------------------------------------------------
        // 4. Bentuk entitas (urut sesuai baris di file)
        // -----------------------------------------------------------------

        foreach (var row in validRows)
        {
            var result = new ImportMasterRowResult
            {
                RowNumber = row.RowNumber,
                FullName = row.StudentName
            };

            // Kelas
            var classKey = ClassKey(row.ClassCode, row.AcademicYear);

            if (!classRooms.TryGetValue(classKey, out var classRoom))
            {
                classRoom = new ClassRoom
                {
                    Id = Guid.NewGuid(),
                    Code = row.ClassCode,
                    Name = row.ClassName.Length > 0 ? row.ClassName : row.ClassCode,
                    Grade = row.Grade,
                    AcademicYear = row.AcademicYear,
                    Description = row.ClassDescription,
                    IsActive = true,
                    IsDeleted = false,
                    CreatedAt = now,
                    CreatedBy = userId
                };

                classRooms[classKey] = classRoom;
                newClassRooms.Add(classRoom);
            }

            var suffix = Suffix(row.ClassCode, row.AcademicYear);

            // Wali (satu nomor HP = satu wali; kakak-adik berbagi wali)
            var phoneKey = NormalizePhone(row.GuardianPhone);

            if (!guardiansByPhone.TryGetValue(phoneKey, out var guardian))
            {
                var code = NextCode("G", suffix, guardianCounters, usedGuardianCodes);

                guardian = new Guardian
                {
                    Id = Guid.NewGuid(),
                    GuardianCode = code,
                    FullName = row.GuardianName,
                    PhoneNumber = phoneKey,
                    Email = row.GuardianEmail,
                    Address = row.GuardianAddress,
                    Relationship = row.Relationship,
                    Occupation = row.GuardianOccupation,
                    IsActive = true,
                    IsDeleted = false,
                    CreatedAt = now,
                    CreatedBy = userId
                };

                guardiansByPhone[phoneKey] = guardian;
                newGuardians.Add(guardian);
            }

            if (!touchedGuardians.Contains(guardian))
            {
                touchedGuardians.Add(guardian);
            }

            // Siswa
            var student = new Student
            {
                Id = Guid.NewGuid(),
                NIS = row.Nis,
                NISN = row.Nisn,
                FullName = row.StudentName,
                Gender = row.Gender,
                BirthPlace = row.BirthPlace,
                BirthDate = row.BirthDate,
                Address = row.StudentAddress,
                ClassRoomId = classRoom.Id,
                GuardianId = guardian.Id,
                Status = row.Status,
                EnrollmentDate = row.EnrollmentDate,
                IsActive = true,
                IsDeleted = false,
                CreatedAt = now,
                CreatedBy = userId
            };

            newStudents.Add(student);

            // Barcode: nomor kartu otomatis, nilai barcode = NIS
            var cardNumber = NextCode("B", suffix, cardCounters, usedCardNumbers);

            newCards.Add(new BarcodeCard
            {
                Id = Guid.NewGuid(),
                StudentId = student.Id,
                CardNumber = cardNumber,
                BarcodeValue = row.Nis,
                IssuedDate = now,
                IsActive = true,
                IsDeleted = false,
                CreatedAt = now,
                CreatedBy = userId
            });

            result.Success = true;
            result.Message = "Berhasil";
            result.StudentId = student.Id;
            result.GuardianCode = guardian.GuardianCode;
            result.CardNumber = cardNumber;
            okResults.Add(result);
        }

        // -----------------------------------------------------------------
        // 4b. Akun login wali. Login mobile memakai NIS anak -> Student -> Guardian -> User,
        //     jadi setiap wali yang dipakai impor ini harus punya User dan Guardian.UserId.
        // -----------------------------------------------------------------

        var guardianRole = await _context.Roles
            .FirstOrDefaultAsync(
                x => x.Name.ToUpper() == "GUARDIAN" && !x.IsDeleted,
                cancellationToken);

        if (guardianRole == null)
        {
            guardianRole = new Role
            {
                Id = Guid.NewGuid(),
                Name = "Guardian",
                Description = "Wali Murid",
                IsActive = true,
                IsDeleted = false,
                CreatedAt = now,
                CreatedBy = userId
            };

            _context.Roles.Add(guardianRole);
        }

        var usedUsernames = (await _context.Users
                .IgnoreQueryFilters()
                .Select(x => x.Username)
                .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Satu hash dipakai bersama (password awal sama); BCrypt per akun akan lambat untuk impor besar.
        var passwordHash = _passwordHasher.Hash(DefaultGuardianPassword);

        var newUsers = new List<User>();

        foreach (var guardian in touchedGuardians.Where(x => x.UserId == null))
        {
            var username = guardian.GuardianCode;
            var n = 0;

            while (!usedUsernames.Add(username))
            {
                n++;
                username = $"{guardian.GuardianCode}_{n}";
            }

            var user = new User
            {
                Id = Guid.NewGuid(),
                RoleId = guardianRole.Id,
                Username = username,
                PasswordHash = passwordHash,
                FullName = guardian.FullName,
                Email = guardian.Email,
                PhoneNumber = guardian.PhoneNumber,
                IsActive = true,
                IsDeleted = false,
                CreatedAt = now,
                CreatedBy = userId
            };

            guardian.UserId = user.Id;
            newUsers.Add(user);
        }

        // -----------------------------------------------------------------
        // 5. Simpan sekali (satu transaksi SaveChanges)
        // -----------------------------------------------------------------

        // Kelas & wali ditambahkan lebih dulu; EF mengurutkan insert berdasar relasi.
        _context.ClassRooms.AddRange(newClassRooms);
        _context.Users.AddRange(newUsers);
        _context.Guardians.AddRange(newGuardians);
        _context.Students.AddRange(newStudents);
        _context.BarcodeCards.AddRange(newCards);

        _activityLog.Record(
            ActivityLogTypes.StudentImported,
            "Data master diimpor",
            $"{newStudents.Count} siswa, {newClassRooms.Count} kelas baru, " +
            $"{newGuardians.Count} wali baru, {newCards.Count} kartu barcode, " +
            $"{newUsers.Count} akun wali");

        await _context.SaveChangesAsync(cancellationToken);

        response.SuccessRows = okResults.Count;
        response.ClassRoomsCreated = newClassRooms.Count;
        response.GuardiansCreated = newGuardians.Count;
        response.StudentsCreated = newStudents.Count;
        response.BarcodeCardsCreated = newCards.Count;
        response.GuardianAccountsCreated = newUsers.Count;
        response.Results = okResults;

        return response;
    }

    // =====================================================================
    // Parsing satu baris
    // =====================================================================

    private static Row? ParseRow(IXLRow xlRow, int rowNumber, out string? error)
    {
        error = null;

        var row = new Row { RowNumber = rowNumber };

        row.ClassCode = GetString(xlRow.Cell(ColClassCode)).ToUpperInvariant();
        row.AcademicYear = GetString(xlRow.Cell(ColAcademicYear));

        if (row.ClassCode.Length == 0)
        {
            error = "Kode Kelas wajib diisi.";
            return null;
        }

        if (row.AcademicYear.Length < 2)
        {
            error = "Tahun Ajaran wajib diisi (contoh 2026/2027).";
            return null;
        }

        row.ClassName = GetString(xlRow.Cell(ColClassName));

        var gradeText = GetString(xlRow.Cell(ColGrade));

        if (gradeText.Length > 0)
        {
            if (!int.TryParse(gradeText, NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out var grade))
            {
                error = $"Tingkat '{gradeText}' harus berupa angka.";
                return null;
            }

            row.Grade = grade;
        }

        row.ClassDescription = NullIfEmpty(GetString(xlRow.Cell(ColClassDescription)));

        row.GuardianName = GetString(xlRow.Cell(ColGuardianName));
        row.GuardianPhone = GetString(xlRow.Cell(ColGuardianPhone));

        if (row.GuardianName.Length == 0)
        {
            error = "Nama Wali wajib diisi.";
            return null;
        }

        if (NormalizePhone(row.GuardianPhone).Length < 8)
        {
            error = "No HP Wali wajib diisi dan valid.";
            return null;
        }

        var relationshipText = GetString(xlRow.Cell(ColGuardianRelationship));

        if (!TryParseRelationship(relationshipText, out var relationship))
        {
            error = $"Hubungan '{relationshipText}' tidak valid. " +
                    "Gunakan Ayah, Ibu, atau Wali.";
            return null;
        }

        row.Relationship = relationship;
        row.GuardianEmail = NullIfEmpty(GetString(xlRow.Cell(ColGuardianEmail)));
        row.GuardianOccupation = NullIfEmpty(GetString(xlRow.Cell(ColGuardianOccupation)));
        row.GuardianAddress = NullIfEmpty(GetString(xlRow.Cell(ColGuardianAddress)));

        row.Nis = GetString(xlRow.Cell(ColNis));
        row.StudentName = GetString(xlRow.Cell(ColStudentName));

        if (row.Nis.Length == 0)
        {
            error = "NIS wajib diisi.";
            return null;
        }

        if (row.StudentName.Length == 0)
        {
            error = "Nama Siswa wajib diisi.";
            return null;
        }

        row.Nisn = NullIfEmpty(GetString(xlRow.Cell(ColNisn)));

        var genderText = GetString(xlRow.Cell(ColGender));

        if (!TryParseGender(genderText, out var gender))
        {
            error = $"Jenis Kelamin '{genderText}' tidak valid. " +
                    "Gunakan Laki-laki atau Perempuan.";
            return null;
        }

        row.Gender = gender;
        row.BirthPlace = NullIfEmpty(GetString(xlRow.Cell(ColBirthPlace)));

        if (!TryGetDate(xlRow.Cell(ColBirthDate), out var birthDate))
        {
            error = "Tanggal Lahir wajib diisi (contoh 2012-05-17).";
            return null;
        }

        row.BirthDate = birthDate;
        row.StudentAddress = NullIfEmpty(GetString(xlRow.Cell(ColStudentAddress)));

        var statusText = GetString(xlRow.Cell(ColStatus));

        if (statusText.Length == 0)
        {
            row.Status = StudentStatus.Active;
        }
        else if (!TryParseStudentStatus(statusText, out var status))
        {
            error = $"Status '{statusText}' tidak valid. Gunakan Aktif atau Tidak Aktif.";
            return null;
        }
        else
        {
            row.Status = status;
        }

        var enrollmentCell = xlRow.Cell(ColEnrollmentDate);

        if (enrollmentCell.IsEmpty())
        {
            row.EnrollmentDate = DateTime.SpecifyKind(
                DateTime.UtcNow.Date, DateTimeKind.Utc);
        }
        else if (!TryGetDate(enrollmentCell, out var enrollment))
        {
            error = "Tanggal Masuk tidak valid (contoh 2026-07-15).";
            return null;
        }
        else
        {
            row.EnrollmentDate = enrollment;
        }

        return row;
    }

    // =====================================================================
    // Kode otomatis
    // =====================================================================

    /// <summary>
    /// [kode kelas tanpa spasi][2 karakter belakang tahun ajaran].
    /// Untuk "2026/2027" hasilnya "27".
    /// </summary>
    private static string Suffix(string classCode, string academicYear)
    {
        var code = new string(classCode
            .Where(c => !char.IsWhiteSpace(c))
            .ToArray())
            .ToUpperInvariant();

        var year = academicYear.Trim();
        var yy = year.Length <= 2 ? year : year[^2..];

        return code + yy;
    }

    /// <summary>
    /// Hasilkan kode berikutnya: prefix + suffix + urutan 2 digit (01, 02, ...).
    /// Urutan dilanjutkan dari kode yang sudah ada di database / file ini
    /// dan dilewati bila bentrok.
    /// </summary>
    private static string NextCode(
        string prefix,
        string suffix,
        Dictionary<string, int> counters,
        HashSet<string> used)
    {
        var stem = prefix + suffix;

        counters.TryGetValue(stem, out var n);

        string code;

        do
        {
            n++;
            code = stem + n.ToString("D2", CultureInfo.InvariantCulture);
        }
        while (used.Contains(code));

        counters[stem] = n;
        used.Add(code);

        return code;
    }

    // =====================================================================
    // Helper
    // =====================================================================

    private static string ClassKey(string code, string academicYear)
        => $"{code.Trim().ToUpperInvariant()}|{academicYear.Trim().ToUpperInvariant()}";

    /// <summary>
    /// Hanya angka; awalan +62 / 62 / 8 diseragamkan menjadi 08...
    /// (Excel sering membuang angka 0 di depan).
    /// </summary>
    private static string NormalizePhone(string value)
    {
        var digits = new string((value ?? string.Empty)
            .Where(char.IsDigit)
            .ToArray());

        if (digits.Length == 0)
        {
            return string.Empty;
        }

        if (digits.StartsWith("62"))
        {
            return "0" + digits[2..];
        }

        if (digits.StartsWith("8"))
        {
            return "0" + digits;
        }

        return digits;
    }

    private static string? NullIfEmpty(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value;

    private static bool IsBlankRow(IXLRow row)
    {
        for (var c = 1; c <= LastColumn; c++)
        {
            if (!string.IsNullOrWhiteSpace(row.Cell(c).GetString()))
            {
                return false;
            }
        }

        return true;
    }

    private static string GetString(IXLCell cell) => cell.GetString().Trim();

    private static void Fail(
        ImportMasterResponse response,
        ImportMasterRowResult result,
        string message)
    {
        result.Success = false;
        result.Message = message;

        response.FailedRows++;
        response.Results.Add(result);
    }

    private static bool TryParseGender(string value, out Gender gender)
    {
        gender = default;

        switch (value.Trim().ToLowerInvariant())
        {
            case "l":
            case "laki-laki":
            case "laki":
            case "pria":
            case "male":
                gender = Gender.Male;
                return true;

            case "p":
            case "perempuan":
            case "wanita":
            case "female":
                gender = Gender.Female;
                return true;

            default:
                return false;
        }
    }

    private static bool TryParseStudentStatus(string value, out StudentStatus status)
    {
        status = default;

        switch (value.Trim().ToLowerInvariant())
        {
            case "aktif":
            case "active":
                status = StudentStatus.Active;
                return true;

            case "tidak aktif":
            case "inactive":
                status = StudentStatus.Inactive;
                return true;

            default:
                return false;
        }
    }

    private static bool TryParseRelationship(
        string value,
        out GuardianRelationship relationship)
    {
        relationship = GuardianRelationship.Guardian;

        switch (value.Trim().ToLowerInvariant())
        {
            case "":
            case "wali":
            case "guardian":
                relationship = GuardianRelationship.Guardian;
                return true;

            case "ayah":
            case "bapak":
            case "father":
                relationship = GuardianRelationship.Father;
                return true;

            case "ibu":
            case "mother":
                relationship = GuardianRelationship.Mother;
                return true;

            default:
                return false;
        }
    }

    private static bool TryGetDate(IXLCell cell, out DateTime value)
    {
        value = default;

        if (cell.IsEmpty())
        {
            return false;
        }

        if (cell.TryGetValue<DateTime>(out var date))
        {
            value = DateTime.SpecifyKind(date.Date, DateTimeKind.Utc);
            return true;
        }

        var text = cell.GetString().Trim();

        if (text.Length == 0)
        {
            return false;
        }

        if (DateTime.TryParseExact(
                text,
                DateFormats,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out date)
            || DateTime.TryParse(
                text,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out date))
        {
            value = DateTime.SpecifyKind(date.Date, DateTimeKind.Utc);
            return true;
        }

        return false;
    }

    private static void ValidateFile(FileUpload file)
    {
        if (file == null)
        {
            throw new ArgumentNullException(nameof(file), "File Excel wajib diupload.");
        }

        if (file.Content == null || file.Content == Stream.Null)
        {
            throw new InvalidOperationException("Content file tidak tersedia.");
        }

        if (file.Content.Length == 0)
        {
            throw new InvalidOperationException("File Excel kosong.");
        }

        if (!string.Equals(
                Path.GetExtension(file.FileName),
                ".xlsx",
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("File harus berformat .xlsx.");
        }
    }
}
