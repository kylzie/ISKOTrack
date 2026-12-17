using ISKOTrack.Data;
using ISKOTrack.Models;
using Microsoft.EntityFrameworkCore;

namespace ISKOTrack.Services;

public class ScholarshipService : IScholarshipService
{
    private readonly ApplicationDbContext _context;

    public ScholarshipService(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<List<Scholarship>> GetListAsync(bool includeUnpublished)
    {
        var query = _context.Scholarships.AsNoTracking();

        if (!includeUnpublished)
        {
            query = query.Where(item =>
                item.PublicationStatus == PublicationStatuses.Active);
        }

        return await query
            .OrderBy(item => item.Deadline)
            .ToListAsync();
    }

    public Task<Scholarship?> FindAsync(int id)
    {
        return _context.Scholarships
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.ScholarshipId == id);
    }

    public async Task<HashSet<int>> GetSavedIdsAsync(string userId)
    {
        var ids = await _context.SavedScholarships
            .Where(saved => saved.UserId == userId)
            .Select(saved => saved.ScholarshipId)
            .ToListAsync();

        return ids.ToHashSet();
    }

    public Task<bool> IsSavedAsync(int scholarshipId, string userId)
    {
        return _context.SavedScholarships.AnyAsync(saved =>
            saved.UserId == userId &&
            saved.ScholarshipId == scholarshipId);
    }

    public Task<bool> HasAppliedAsync(int scholarshipId, string userId)
    {
        return _context.Applications.AnyAsync(application =>
            application.ScholarshipId == scholarshipId &&
            application.StudentProfile!.UserId == userId);
    }

    public async Task CreateAsync(Scholarship scholarship)
    {
        _context.Scholarships.Add(scholarship);
        await _context.SaveChangesAsync();
    }

    public async Task<bool> UpdateAsync(int id, Scholarship values)
    {
        var existing = await _context.Scholarships
            .FirstOrDefaultAsync(item => item.ScholarshipId == id);

        if (existing == null)
        {
            return false;
        }

        existing.Title = values.Title;
        existing.Provider = values.Provider;
        existing.Description = values.Description;
        existing.Deadline = values.Deadline;
        existing.AwardAmount = values.AwardAmount;
        existing.OpensAtUtc = values.OpensAtUtc;
        existing.PublicationStatus = values.PublicationStatus;

        await _context.SaveChangesAsync();

        return true;
    }

    public async Task<DeleteOutcome> DeleteAsync(int id)
    {
        var scholarship = await _context.Scholarships
            .FirstOrDefaultAsync(item => item.ScholarshipId == id);

        if (scholarship == null)
        {
            return DeleteOutcome.NotFound;
        }

        // Applications keep their history, so a scholarship with applications is set to Inactive instead.
        if (await _context.Applications.AnyAsync(application => application.ScholarshipId == id))
        {
            return DeleteOutcome.HasApplications;
        }

        _context.Scholarships.Remove(scholarship);
        await _context.SaveChangesAsync();

        return DeleteOutcome.Deleted;
    }
}
