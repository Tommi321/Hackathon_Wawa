
using Hackathon_Wawa.Api.Services;

using Hackathon_Wawa.Shared.Dtos;

using Microsoft.AspNetCore.Mvc;



namespace Hackathon_Wawa.Api.Controllers;



[ApiController]

[Route("api/[controller]")]

public class CategoriesController(IReportService reportService) : ControllerBase

{

    [HttpGet]

    public async Task<ActionResult<List<CategoryDto>>> GetAll()

    {

        return Ok(await reportService.GetCategoriesAsync());

    }

}

