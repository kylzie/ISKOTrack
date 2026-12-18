using ISKOTrack.Data;
using ISKOTrack.Models;
using Microsoft.EntityFrameworkCore;

namespace ISKOTrack.Services;

public class SavedScholarshipService : ISavedScholarshipService
{
    private readonly ApplicationDbContext _context;

    public SavedScholarshipService(ApplicationDbContext context)
    {
        _context = context;
    }

    public Task<List<SavedScholarship>> GetListAsync(string userId)
    {
        return _context.SavedScholarships
            .AsNoTracking()
            .Include(saved => saved.Scholarship)
            .Where(saved =>
                saved.UserId == userId &&
                saved.Scholarship!.PublicationStatus == PublicationStatuses.Active)
            .OrderByDescending(saved => saved.SavedAtUtc)
            .ToListAsync();
    }

    public async Task<bool> SaveAsync(string userId, int scholarshipId)
    {
        var exists = await _context.Scholarships.AnyAsync(item =>
            item.ScholarshipId == scholarshipId &&
            item.PublicationStatus == PublicationStatuses.Active);

        if (!exists)
        {
            return false;
        }

        var alreadySaved = await _context.SavedScholarships.AnyAsync(saved =>
            saved.UserId == userId && saved.ScholarshipId == scholarshipId);

        if (!alreadySaved)
        {
            _context.SavedScholarships.Add(new SavedScholarship
            {
                UserId = userId,
                ScholarshipId = scholarshipId,
                SavedAtUtc = DateTime.UtcNow
            });

            await _context.SaveChangesAsync();
        }

        return true;
    }

    public async Task UnsaveAsync(string userId, int scholarshipId)
    {
        var saved = await _context.SavedScholarships.FirstOrDefaultAsync(item =>
            item.UserId == userId && item.ScholarshipId == scholarshipId);

        if (saved != null)
        {
            _context.SavedScholarships.Remove(saved);
            await _context.SaveChangesAsync();
        }
    }
}
