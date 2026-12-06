
using Hackathon_Wawa.Api.Services;

using Hackathon_Wawa.Shared.Dtos;

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;



namespace Hackathon_Wawa.Api.Controllers;



[ApiController]

[Route("api/[controller]")]

public class ReportsController(IReportService reportService) : ControllerBase

{

    [HttpGet]

    public async Task<ActionResult<List<ReportDto>>> GetActive()

    {

        return Ok(await reportService.GetActiveReportsAsync());

    }



    [Authorize("VerifiedOnly")]
    [HttpPost]

    public async Task<ActionResult<ReportDto>> Create(CreateReportRequest request)

    {

        var created = await reportService.CreateReportAsync(request);

        if (created is null) return BadRequest("Nieprawidłowa kategoria.");



        return CreatedAtAction(nameof(GetActive), new { id = created.Id }, created);

    }



    [Authorize("VerifiedOnly")]
    [HttpPost("{id:guid}/vote")]

    public async Task<ActionResult<ReportDto>> Vote(Guid id, VoteRequest request)

    {

        var updated = await reportService.VoteAsync(id, request.IsConfirmed);

        if (updated is null) return NotFound("Nie znaleziono zgłoszenia.");



        return Ok(updated);

    }

}

