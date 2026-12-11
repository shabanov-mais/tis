using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaskApi.Data;
using TaskApi.Mappers;

namespace TaskApi.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class RanksController : ControllerBase
{
    private readonly AppDbContext _db;

    public RanksController(AppDbContext db) => _db = db;

    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var ranks = await _db.UserRanks
            .AsNoTracking()
            .OrderBy(r => r.IsMilitary ? 0 : 1)
            .ThenBy(r => r.HierarchyOrder)
            .ThenBy(r => r.Name)
            .ToListAsync();
        return Ok(ranks.Select(UserRankMapper.ToDto).ToList());
    }
}
