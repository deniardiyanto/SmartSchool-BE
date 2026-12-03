using Microsoft.AspNetCore.Http;

namespace SmartSchool.API.Requests.Master.Import;

public class ImportMasterRequest
{
    public IFormFile File { get; set; } = null!;
}
