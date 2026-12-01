using Microsoft.AspNetCore.Mvc;
using FoodManagementProject.Models;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace FoodManagementProject.Controllers
{
    // a user reports someone else's public recipe, moderators can either unpublish it (make it private) or dismiss it
    [Authorize(Roles = AppRoles.Regular)]
    public class RecipeReportsController : Controller
    {
        // recipe reports have no forwarding, only open;
        private const int MaxOpenPerUser = 20; // limit in order not to flood the moderators

        private readonly FoodManagementDbContext _context;

        public RecipeReportsController(FoodManagementDbContext context)
        {
            _context = context;
        }

        private static DateTime Now => DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified);

        private int CurrentUserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        // the user's own recipe reports
        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var userId = CurrentUserId;

            var reports = await _context.RecipeReports.AsNoTracking().Include(r => r.Recipe).Where(r => r.ReportedBy == userId).OrderByDescending(r => r.DateCreated).ToListAsync();

            return View(reports);
        }

        // one open report per recipe per user, can't be reported twice
        private Task<bool> HasOpenReportAsync(int userId, int recipeId)
        {
            return _context.RecipeReports.AnyAsync(r => r.ReportedBy == userId && r.RecipeId == recipeId && r.ReportStatus == RecipeReportStatuses.Open);
        }

        // only public recipes written by someone else can be reported
        private async Task<RecipeReportFormViewModel?> BuildFormAsync(int recipeId, RecipeReportFormViewModel? posted = null)
        {
            var userId = CurrentUserId;

            var recipe = await _context.Recipes.AsNoTracking().Include(r => r.Author).FirstOrDefaultAsync(r => r.RecipeId == recipeId && r.Visibility == RecipeVisibilities.Public && r.AuthorId != userId);

            if (recipe == null)
            {
                return null;
            }

            return new RecipeReportFormViewModel
            {
                RecipeId = recipeId,
                Reason = posted?.Reason ?? string.Empty,
                Note = posted?.Note,
                RecipeTitle = recipe.Title,
                AuthorName = recipe.Author.DisplayName
            };
        }

        [HttpGet]
        public async Task<IActionResult> Create(int recipeId)
        {
            if (await HasOpenReportAsync(CurrentUserId, recipeId))
            {
                TempData["RecipeReportError"] = "You already have an open report on this recipe.";
                return RedirectToAction(nameof(Index));
            }

            var model = await BuildFormAsync(recipeId);
            if (model == null)
            {
                return NotFound();
            }

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(RecipeReportFormViewModel form)
        {
            var userId = CurrentUserId;
            var note = string.IsNullOrWhiteSpace(form.Note) ? null : form.Note.Trim();

            var model = await BuildFormAsync(form.RecipeId, form);

            if (model == null)
            {
                return NotFound();
            }

            if (!RecipeReportReasons.All.Any(r => r.Value == form.Reason))
            {
                ModelState.AddModelError(nameof(form.Reason), "Choose a reason.");
            }

            // marking "something else" needs an explanation for what is wrong exactly
            if (form.Reason == RecipeReportReasons.Other && note == null)
            {
                ModelState.AddModelError(nameof(form.Note), "Add a short note so the moderator knows what to check.");
            }

            if (await HasOpenReportAsync(userId, form.RecipeId))
            {
                ModelState.AddModelError("", "You already have an open report on this recipe.");
            }

            var openCount = await _context.RecipeReports.CountAsync(r => r.ReportedBy == userId && r.ReportStatus == RecipeReportStatuses.Open);

            if (openCount >= MaxOpenPerUser)
            {
                ModelState.AddModelError("", $"You can have at most {MaxOpenPerUser} open reports.");
            }

            if (!ModelState.IsValid)
            {
                return View(model);
            }

            _context.RecipeReports.Add(new RecipeReport
            {
                RecipeId = form.RecipeId,
                ReportedBy = userId,
                Reason = form.Reason,
                Note = note,
                ReportStatus = RecipeReportStatuses.Open,
                DateCreated = Now
            });

            await _context.SaveChangesAsync();

            TempData["RecipeReportMessage"] = "Thank you. Your report was sent for review.";
            return RedirectToAction(nameof(Index));
        }

        // withdrawing a report that has not been handled yet; once a moderator has handled it, it stays as a record
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Cancel(int id)
        {
            var userId = CurrentUserId;

            var removed = await _context.RecipeReports.Where(r => r.ReportId == id && r.ReportedBy == userId && r.ReportStatus == RecipeReportStatuses.Open).ExecuteDeleteAsync();

            TempData[removed > 0 ? "RecipeReportMessage" : "RecipeReportError"] = removed > 0 ? "Report withdrawn." : "That report can no longer be withdrawn.";
            return RedirectToAction(nameof(Index));
        }
    }
}
