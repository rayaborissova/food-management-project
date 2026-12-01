using System.Security.Claims;
using FoodManagementProject.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

namespace FoodManagementProject.Services
{
    public static class AuthCookieEvents
    {
        // runs for every authenticated request and rejects the session for deleted or deactivated accounts, or accounts that have had role changes 
        public static async Task ValidateAsync(CookieValidatePrincipalContext context)
        {
            if (!int.TryParse(context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            {
                await RejectAsync(context);
                return;
            }

            var db = context.HttpContext.RequestServices.GetRequiredService<FoodManagementDbContext>();

            // one small db query on every request, makes sure the admin actions take effect immediately
            var user = await db.AppUsers.AsNoTracking().Where(u => u.UserId == userId).Select(u => new { u.IsActive, u.UserRole, u.SecurityStamp }).FirstOrDefaultAsync();

            //
            if (user == null || !user.IsActive
                // role in cookie is fixed at login, if any change is made by the admin, the user needs to log in again
                || user.UserRole != context.Principal!.FindFirstValue(ClaimTypes.Role)
                // the stamp changes when the password changes, signing out all other devices
                || user.SecurityStamp.ToString() != context.Principal.FindFirstValue(AuthSignIn.StampClaim))
            {
                await RejectAsync(context);
            }
        }

        // removes the user from this request and deletes the login cookie
        private static async Task RejectAsync(CookieValidatePrincipalContext context)
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        }
    }
}
