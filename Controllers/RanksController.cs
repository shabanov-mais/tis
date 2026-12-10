using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaskApi.Data;

namespace TaskApi.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class RanksController : ControllerBase
{
    private readonly AppDbContext _db;

    public RanksController(AppDbContext db) => _db = db;

    [HttpGet]
    public async Task<IActionResult> GetAll() => Ok(await _db.UserRanks
        .AsNoTracking()
        .OrderBy(r => r.IsMilitary ? 0 : 1)
        .ThenBy(r => r.HierarchyOrder)
        .ThenBy(r => r.Name)
        .Select(r => new
        {
            r.Id,
            r.Name,
            r.IsMilitary,
            r.HierarchyOrder
        })
        .ToListAsync());
}
