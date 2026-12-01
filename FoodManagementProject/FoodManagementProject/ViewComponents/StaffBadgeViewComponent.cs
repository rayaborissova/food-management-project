using Microsoft.AspNetCore.Mvc;
using FoodManagementProject.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc.ViewComponents;
using Microsoft.AspNetCore.Html;

namespace FoodManagementProject.ViewComponents
{
    // counts are needed in the shared layout on every page, used in _Layout.cshtml with the kind names
    public class StaffBadgeViewComponent : ViewComponent
    {
        private readonly FoodManagementDbContext _context;

        public StaffBadgeViewComponent(FoodManagementDbContext context)
        {
            _context = context;
        }

        // the number of items waiting for a staff role is shown next to its menu link
        public async Task<IViewComponentResult> InvokeAsync(string kind)
        {
            var count = kind switch
            {
                "suggestions" => await _context.IngredientRequests.CountAsync(r => r.RequestStatus == RequestStatuses.Pending),
                // the moderator's queue
                "open-reports" => await _context.IngredientReports.CountAsync(r => r.ReportStatus == ReportStatuses.Open),
                // the admin's queue
                "reports" => await _context.IngredientReports.CountAsync(r => r.ReportStatus == ReportStatuses.Forwarded),
                "recipe-reports" => await _context.RecipeReports.CountAsync(r => r.ReportStatus == RecipeReportStatuses.Open),
                _ => 0
            };

            // html here is ok as it is inserted as a number, not user input
            return new HtmlContentViewComponentResult(new HtmlString(count > 0 ? $"<span class=\"nav-badge\">{count}<span class=\"visually-hidden\"> waiting</span></span>" : string.Empty));
        }
    }
}
