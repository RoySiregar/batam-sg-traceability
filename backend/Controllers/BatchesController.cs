using BatamSg.Api.Contracts;
using BatamSg.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace BatamSg.Api.Controllers;

[ApiController]
[Route("api/batches")]
public sealed class BatchesController : ControllerBase
{
    private readonly BatchService _batches;

    public BatchesController(BatchService batches)
    {
        _batches = batches;
    }

    [HttpPost]
    [RequestSizeLimit(25_000_000)]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> Create(
        [FromForm] CreateBatchForm form,
        CancellationToken cancellationToken)
    {
        try
        {
            var batch = await _batches.CreateAsync(form, cancellationToken);
            return CreatedAtAction(nameof(Get), new { batchId = batch.BatchId }, batch);
        }
        catch (ApiException ex)
        {
            return Problem(statusCode: ex.StatusCode, title: "Batch creation failed", detail: ex.Message);
        }
    }

    [HttpGet]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
    {
        return Ok(await _batches.GetListAsync(cancellationToken));
    }

    [HttpGet("{batchId}")]
    public async Task<IActionResult> Get(string batchId, CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await _batches.GetDetailAsync(batchId, cancellationToken));
        }
        catch (ApiException ex)
        {
            return Problem(statusCode: ex.StatusCode, title: "Batch not found", detail: ex.Message);
        }
    }

    [HttpPost("{batchId}/signatures")]
    public async Task<IActionResult> SubmitSignature(
        string batchId,
        [FromBody] SignatureRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await _batches.SubmitSignatureAsync(batchId, request, cancellationToken);
            return result.AlreadyQueued ? Ok(result) : Accepted(result);
        }
        catch (ApiException ex)
        {
            return Problem(statusCode: ex.StatusCode, title: "Signature rejected", detail: ex.Message);
        }
    }
}
