using System.Security.Claims;
using FoodManagementProject.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace FoodManagementProject.Services
{
    // login, registration, and the profile page all call it, so the cookie always contains the same claim
    public static class AuthSignIn
    {
        public const string StampClaim = "security_stamp"; // compared with the database on every request in Services/AuthCookieEvents

        public static Task SignInAsync(HttpContext httpContext, AppUser user, bool isPersistent)
        {
            // role and stamp are stored so changes to them can be detected later
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, user.UserId.ToString()),
                new(ClaimTypes.Name, user.DisplayName), // the display name in the menu comes from here; the profile page re-signs the user after a name change
                new(ClaimTypes.Email, user.Email),
                new(ClaimTypes.Role, user.UserRole),
                new(StampClaim, user.SecurityStamp.ToString())
            };

            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);

            return httpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, 
                new ClaimsPrincipal(identity), new AuthenticationProperties { IsPersistent = isPersistent }); // what keep me signed in changes
        }
    }
}
