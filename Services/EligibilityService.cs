using ISKOTrack.Data;
using ISKOTrack.Models;
using Microsoft.EntityFrameworkCore;

namespace ISKOTrack.Services;

public class EligibilityService : IEligibilityService
{
    private readonly ApplicationDbContext _context;

    public EligibilityService(ApplicationDbContext context)
    {
        _context = context;
    }

    public Task<Scholarship?> FindScholarshipAsync(int scholarshipId)
    {
        return _context.Scholarships
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.ScholarshipId == scholarshipId);
    }

    public Task<List<EligibilityCriterion>> GetCriteriaAsync(int scholarshipId)
    {
        return _context.EligibilityCriteria
            .AsNoTracking()
            .Where(item => item.ScholarshipId == scholarshipId)
            .OrderBy(item => item.Field)
            .ToListAsync();
    }

    public Task<EligibilityCriterion?> FindAsync(int id, int? scholarshipId = null)
    {
        return _context.EligibilityCriteria
            .AsNoTracking()
            .Include(item => item.Scholarship)
            .FirstOrDefaultAsync(item =>
                item.EligibilityCriteriaId == id
                && (scholarshipId == null || item.ScholarshipId == scholarshipId));
    }

    public async Task AddAsync(EligibilityCriterion criterion)
    {
        _context.EligibilityCriteria.Add(criterion);
        await _context.SaveChangesAsync();
    }

    public async Task<bool> UpdateAsync(int id, int scholarshipId, EligibilityCriterion values)
    {
        var existing = await _context.EligibilityCriteria
            .FirstOrDefaultAsync(item =>
                item.EligibilityCriteriaId == id && item.ScholarshipId == scholarshipId);

        if (existing == null)
        {
            return false;
        }

        existing.Field = values.Field;
        existing.Operator = values.Operator;
        existing.RequiredValue = values.RequiredValue;
        existing.IsStrict = values.IsStrict;

        await _context.SaveChangesAsync();

        return true;
    }

    public async Task<bool> DeleteAsync(int id, int scholarshipId)
    {
        var existing = await _context.EligibilityCriteria
            .FirstOrDefaultAsync(item =>
                item.EligibilityCriteriaId == id && item.ScholarshipId == scholarshipId);

        if (existing == null)
        {
            return false;
        }

        _context.EligibilityCriteria.Remove(existing);
        await _context.SaveChangesAsync();

        return true;
    }
}
