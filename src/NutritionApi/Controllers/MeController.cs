using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NutritionApi.Auth;
using NutritionApi.Data;
using NutritionApi.Data.Entities;
using NutritionApi.Dtos;
using NutritionApi.Services;

namespace NutritionApi.Controllers;

public class MeController : BaseApiController
{
    private readonly AppDbContext _db;
    private readonly ICurrentUser _cu;
    private readonly IS3StorageService _s3;
    private readonly IAuditService _audit;

    public MeController(AppDbContext db, ICurrentUser cu, IS3StorageService s3, IAuditService audit)
    { _db = db; _cu = cu; _s3 = s3; _audit = audit; }

    private Guid Uid => UserIdOrThrow(_cu);

    [HttpGet("me")]
    public async Task<UserDto> GetMe()
    {
        var u = await _db.Users.FirstAsync(x => x.Id == Uid);
        return new UserDto(u.Id, u.Email, u.Phone, u.DisplayName, u.EmailVerifiedAt != null, u.PhoneVerifiedAt != null, u.CreatedAt);
    }

    [HttpPut("me")]
    public async Task<UserDto> UpdateMe([FromBody] UpdateUserRequest req)
    {
        var u = await _db.Users.FirstAsync(x => x.Id == Uid);
        u.DisplayName = req.DisplayName;
        await _db.SaveChangesAsync();
        await _audit.LogAsync(Uid, "user.update", "User", u.Id.ToString());
        return new UserDto(u.Id, u.Email, u.Phone, u.DisplayName, u.EmailVerifiedAt != null, u.PhoneVerifiedAt != null, u.CreatedAt);
    }

    [HttpGet("me/profile")]
    public async Task<IActionResult> GetProfile()
    {
        var p = await _db.UserProfiles.FirstOrDefaultAsync(x => x.UserId == Uid);
        if (p == null) return Ok(new ProfileDto(null, null, null, null, "Metric", "UTC"));
        return Ok(new ProfileDto(p.Sex?.ToString(), p.BirthDate, p.HeightCm, p.ActivityLevel?.ToString(), p.Units.ToString(), p.Timezone));
    }

    [HttpPut("me/profile")]
    public async Task<IActionResult> UpdateProfile([FromBody] UpdateProfileRequest req)
    {
        var p = await _db.UserProfiles.FirstOrDefaultAsync(x => x.UserId == Uid);
        if (p == null)
        {
            p = new UserProfile { UserId = Uid };
            _db.UserProfiles.Add(p);
        }
        if (req.Sex != null) p.Sex = Enum.Parse<Sex>(req.Sex, true);
        if (req.BirthDate.HasValue) p.BirthDate = req.BirthDate;
        if (req.HeightCm.HasValue) p.HeightCm = req.HeightCm;
        if (req.ActivityLevel != null) p.ActivityLevel = Enum.Parse<ActivityLevel>(req.ActivityLevel, true);
        if (req.Units != null) p.Units = Enum.Parse<UnitSystem>(req.Units, true);
        if (req.Timezone != null) p.Timezone = req.Timezone;
        await _db.SaveChangesAsync();
        return Ok(new ProfileDto(p.Sex?.ToString(), p.BirthDate, p.HeightCm, p.ActivityLevel?.ToString(), p.Units.ToString(), p.Timezone));
    }

    [HttpGet("me/goals")]
    public async Task<List<GoalDto>> GetGoals()
    {
        var goals = await _db.Goals.Where(g => g.UserId == Uid).OrderByDescending(g => g.EffectiveFrom).ToListAsync();
        return goals.Select(g => new GoalDto(g.EffectiveFrom, g.TargetKcal, g.ProteinG, g.CarbsG, g.FatG)).ToList();
    }

    [HttpPut("me/goals")]
    public async Task<GoalDto> SetGoal([FromBody] SetGoalRequest req)
    {
        var g = await _db.Goals.FirstOrDefaultAsync(x => x.UserId == Uid && x.EffectiveFrom == req.EffectiveFrom);
        if (g == null)
        {
            g = new Goal { UserId = Uid, EffectiveFrom = req.EffectiveFrom };
            _db.Goals.Add(g);
        }
        g.TargetKcal = req.TargetKcal; g.ProteinG = req.ProteinG; g.CarbsG = req.CarbsG; g.FatG = req.FatG;
        await _db.SaveChangesAsync();
        return new GoalDto(g.EffectiveFrom, g.TargetKcal, g.ProteinG, g.CarbsG, g.FatG);
    }

    /// <summary>GDPR erasure: hard-delete all user rows (DB cascade), S3 objects, and keep an AuditLog record.</summary>
    [HttpDelete("me")]
    public async Task<IActionResult> DeleteMe()
    {
        var uid = Uid;
        await _audit.LogAsync(uid, "gdpr.erasure.requested", "User", uid.ToString());
        // delete S3 objects first (photos, exports, uploads)
        await _s3.DeletePrefixAsync($"users/{uid}/");
        // hard delete user row; FK cascades remove all owned data
        var user = await _db.Users.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.Id == uid);
        if (user != null)
        {
            _db.Users.Remove(user);
            await _db.SaveChangesAsync();
        }
        await _audit.LogAsync(null, "gdpr.erasure.completed", "User", uid.ToString());
        return Ok(new { erased = true });
    }
}
