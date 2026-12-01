using FoodManagementProject.Models;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace FoodManagementProject.Controllers
{
    // base for every controller that works on the household data; household is looked up from the login, never taken from the form
    [Authorize(Roles = AppRoles.Regular)]
    public abstract class HouseholdControllerBase : Controller
    {

        protected int UserId { get; private set; }
        protected int HouseholdId { get; private set; }

        // runs before every action of the controllers that inherit from this class
        public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) // no valid user id, sent back to login
            {
                context.Result = new ChallengeResult();
                return;
            }

            var db = context.HttpContext.RequestServices.GetRequiredService<FoodManagementDbContext>();

            var householdId = await db.HouseholdMembers.Where(m => m.UserId == userId).Select(m => (int?)m.HouseholdId).FirstOrDefaultAsync(); // selecting the household id that the user belongs to

            if (householdId == null) // shouldn't happen as every user is assigned a personal household upon login, just a check
            {
                await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                context.Result = RedirectToAction("Login", "Account"); // user redirected to login if no household is detected
                return;
            }

            UserId = userId;
            HouseholdId = householdId.Value;

            await next();
        }

    }
}
