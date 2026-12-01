using FoodManagementProject.Models;
using Microsoft.EntityFrameworkCore;

namespace FoodManagementProject.Services
{
    // shared by the moderator and admin 
    public static class IngredientReportLoader
    {
        //loading a report in the given status for a decision
        public static async Task<ReportDecisionViewModel?> LoadDecisionAsync(
            FoodManagementDbContext context, int id, string status, string? note = null, string? resolution = null)
        {
            var report = await context.IngredientReports.AsNoTracking().Include(r => r.Ingredient).ThenInclude(i => i.Category)
                .Include(r => r.Reporter).Include(r => r.SuggestedCategory).Include(r => r.Reviewer).FirstOrDefaultAsync(r => r.ReportId == id && r.ReportStatus == status);

            if (report == null)
            {
                return null;
            }

            var others = await context.IngredientReports.CountAsync(r => r.IngredientId == report.IngredientId && r.ReportId != id 
            && (r.ReportStatus == ReportStatuses.Open || r.ReportStatus == ReportStatuses.Forwarded)); // each role sees the report its meant to decide - open status for mods, and forwarded status for admins

            return new ReportDecisionViewModel
            {
                ReportId = id,
                Note = note, 
                Resolution = resolution,
                Report = report,
                OtherActiveReports = others // if other active reports exist, it is more credible that the problem exists
            };
        }
    }
}
