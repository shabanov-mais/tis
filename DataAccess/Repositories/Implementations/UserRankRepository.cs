using Microsoft.EntityFrameworkCore;
using TaskApi.DataAccess;
using TaskApi.DataAccess.Repositories.Interfaces;

namespace TaskApi.DataAccess.Repositories.Implementations;

public class UserRankRepository : IUserRankRepository
{
    private readonly AppDbContext _context;

    public UserRankRepository(AppDbContext context) => _context = context;

    public Task<List<UserRank>> GetAllAsync() =>
        _context.UserRanks
            .AsNoTracking()
            .ToListAsync();

    public Task<List<UserRank>> GetAllOrderedAsync() =>
        _context.UserRanks
            .AsNoTracking()
            .OrderBy(r => r.IsMilitary ? 0 : 1)
            .ThenBy(r => r.HierarchyOrder)
            .ThenBy(r => r.Name)
            .ToListAsync();

    public Task<UserRank?> GetByNameAsync(string name) =>
        _context.UserRanks
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Name.ToLower() == name.ToLower());
}
