using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SmartSchool.API.Requests.Master.Import;
using SmartSchool.API.Responses;
using SmartSchool.Application.Features.Master.Import.Contracts;
using SmartSchool.Application.Features.Master.Import.Interfaces;
using ApplicationFileUpload = SmartSchool.Application.Common.Models.FileUpload;

namespace SmartSchool.API.Controllers.Master;

[ApiController]
[Route("api/master/import")]
public class MasterImportController : ControllerBase
{
    private readonly IMasterImportService _importService;

    public MasterImportController(IMasterImportService importService)
    {
        _importService = importService;
    }

    /// <summary>
    /// Impor Kelas, Wali, Siswa, dan Barcode sekaligus dari satu template Excel.
    /// </summary>
    [HttpPost]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(
        typeof(ApiResponse<ImportMasterResponse>),
        StatusCodes.Status200OK)]
    [ProducesResponseType(
        typeof(ImportMasterResponse),
        StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Import(
        [FromForm] ImportMasterRequest request,
        CancellationToken cancellationToken)
    {
        if (request.File == null || request.File.Length == 0)
        {
            return BadRequest(
                ApiResponse<ImportMasterResponse>.Fail(
                    "File Excel wajib diupload."));
        }

        await using var stream = request.File.OpenReadStream();

        var upload = new ApplicationFileUpload
        {
            FileName = request.File.FileName,
            ContentType = request.File.ContentType,
            Content = stream
        };

        var result = await _importService.ImportAsync(
            upload,
            cancellationToken);

        if (result.FailedRows > 0)
        {
            return BadRequest(result);
        }

        return Ok(
            ApiResponse<ImportMasterResponse>.Ok(
                result,
                "Data master berhasil diimport."));
    }
}
