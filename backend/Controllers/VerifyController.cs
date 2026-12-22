using BatamSg.Api.Contracts;
using BatamSg.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace BatamSg.Api.Controllers;

[ApiController]
[Route("api/verify")]
public sealed class VerifyController : ControllerBase
{
    private readonly BatchService _batches;

    public VerifyController(BatchService batches)
    {
        _batches = batches;
    }

    [HttpPost]
    [RequestSizeLimit(25_000_000)]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> Verify(
        [FromForm] VerifyRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await _batches.VerifyAsync(request, cancellationToken));
        }
        catch (ApiException ex)
        {
            return Problem(statusCode: ex.StatusCode, title: "Verification failed", detail: ex.Message);
        }
    }
}
