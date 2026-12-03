using SmartSchool.Application.Common.Models;
using SmartSchool.Application.Features.Master.Import.Contracts;

namespace SmartSchool.Application.Features.Master.Import.Interfaces;

public interface IMasterImportService
{
    Task<ImportMasterResponse> ImportAsync(
        FileUpload file,
        CancellationToken cancellationToken = default);
}
