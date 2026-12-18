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

    public async Task<List<Scholarship>> GetListAsync(
        bool includeUnpublished,
        ScholarshipFilter? filter = null,
        DateTime? today = null)
    {
        var query = _context.Scholarships.AsNoTracking();
        var start = (today ?? DateTime.Today).Date;

        if (!includeUnpublished)
        {
            query = query.Where(item =>
                item.PublicationStatus == PublicationStatuses.Active);
        }

        if (filter != null)
        {
            if (!string.IsNullOrWhiteSpace(filter.College))
            {
                var college = filter.College.Trim();

                // A scholarship with no college rule is open to every college.
                query = query.Where(item =>
                    !item.EligibilityCriteria.Any(rule => rule.Field == "College")
                    || item.EligibilityCriteria.Any(rule => rule.Field == "College" && rule.RequiredValue == college));
            }

            if (filter.MinAmount != null)
            {
                query = query.Where(item => item.AwardAmount >= filter.MinAmount);
            }

            if (filter.OpenOnly)
            {
                query = query.Where(item => item.Deadline >= start);
            }

            if (filter.ClosingWithinDays != null)
            {
                var last = start.AddDays(filter.ClosingWithinDays.Value);
                query = query.Where(item => item.Deadline >= start && item.Deadline <= last);
            }
        }

        if (filter?.Sort == "amount")
        {
            // Sorted in memory: the list is short, and not every database can sort decimals.
            var all = await query.ToListAsync();

            return all
                .OrderByDescending(item => item.AwardAmount ?? 0m)
                .ThenBy(item => item.Deadline)
                .ToList();
        }

        query = filter?.Sort == "title"
            ? query.OrderBy(item => item.Title)
            : query.OrderBy(item => item.Deadline);

        return await query.ToListAsync();
    }

    public Task<Scholarship?> FindAsync(int id)
    {
        return _context.Scholarships
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.ScholarshipId == id);
    }

    public Task<StudentMatches> GetMatchesAsync(string? userId, IEnumerable<int> scholarshipIds)
    {
        return EligibilityMatcher.LoadAsync(_context, userId, scholarshipIds);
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

    public async Task CreateAsync(Scholarship scholarship, NewImage? image = null)
    {
        if (image != null)
        {
            scholarship.Image = new StoredImage { ContentType = image.ContentType, Data = image.Data };
        }

        _context.Scholarships.Add(scholarship);
        await _context.SaveChangesAsync();
    }

    public async Task<bool> UpdateAsync(int id, Scholarship values, NewImage? image = null, bool removeImage = false)
    {
        var existing = await _context.Scholarships
            .Include(item => item.Image)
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

        if (image != null || removeImage)
        {
            if (existing.Image != null)
            {
                _context.StoredImages.Remove(existing.Image);
                existing.Image = null;
            }

            if (image != null)
            {
                existing.Image = new StoredImage { ContentType = image.ContentType, Data = image.Data };
            }
        }

        await _context.SaveChangesAsync();

        return true;
    }

    public async Task<DeleteOutcome> DeleteAsync(int id)
    {
        var scholarship = await _context.Scholarships
            .Include(item => item.Image)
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

        if (scholarship.Image != null)
        {
            _context.StoredImages.Remove(scholarship.Image);
        }

        _context.Scholarships.Remove(scholarship);
        await _context.SaveChangesAsync();

        return DeleteOutcome.Deleted;
    }

    public Task<StoredImage?> GetImageAsync(int scholarshipId)
    {
        return _context.Scholarships
            .AsNoTracking()
            .Where(item => item.ScholarshipId == scholarshipId && item.ImageId != null)
            .Select(item => item.Image)
            .FirstOrDefaultAsync();
    }
}
