using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartSchool.API.Extensions;
using SmartSchool.API.Responses;
using SmartSchool.Application.Features.Wali.Contracts;
using SmartSchool.Application.Features.Wali.Interfaces;

namespace SmartSchool.API.Controllers;

/// <summary>
/// Endpoint aplikasi wali murid. Wajib token hasil api/auth/login
/// dengan role GUARDIAN dan clientType MOBILE.
/// </summary>
[ApiController]
[Route("api/wali")]
[Authorize(Policy = AuthenticationExtensions.GuardianPolicy)]
public class WaliController : ControllerBase
{
    private readonly IWaliPortalService _service;

    public WaliController(IWaliPortalService service)
    {
        _service = service;
    }

    /// <summary>Daftar anak milik wali yang login.</summary>
    [HttpGet("students")]
    public async Task<IActionResult> GetStudents()
    {
        var result = await _service.GetChildrenAsync();

        return Ok(ApiResponse<List<WaliChildDto>>.Ok(
            result, "Students loaded."));
    }

    /// <summary>Ringkasan beranda. studentId kosong = anak pertama.</summary>
    [HttpGet("home")]
    public async Task<IActionResult> GetHome(
        [FromQuery] Guid? studentId)
    {
        var result = await _service.GetHomeAsync(studentId);

        return Ok(ApiResponse<WaliHomeResponse>.Ok(
            result, "Home loaded."));
    }

    /// <summary>Presensi anak pada satu bulan (month = yyyy-MM).</summary>
    [HttpGet("attendance")]
    public async Task<IActionResult> GetAttendance(
        [FromQuery] Guid? studentId,
        [FromQuery] string? month)
    {
        var result = await _service.GetAttendanceAsync(studentId, month);

        return Ok(ApiResponse<WaliAttendanceResponse>.Ok(
            result, "Attendance loaded."));
    }

    /// <summary>Poin pelanggaran anak beserta riwayatnya.</summary>
    [HttpGet("points")]
    public async Task<IActionResult> GetPoints(
        [FromQuery] Guid? studentId)
    {
        var result = await _service.GetPointsAsync(studentId);

        return Ok(ApiResponse<WaliPointsResponse>.Ok(
            result, "Points loaded."));
    }
}
