using FoodManagementProject.Models;
using Microsoft.AspNetCore.Mvc;
using System.Diagnostics;

namespace FoodManagementProject.Controllers
{
    public class HomeController : Controller
    {
        // home has no page on its own, but rather sends every role to its start page
        public IActionResult Index()
        {
            if (User.Identity?.IsAuthenticated != true) // to prevent a dead-end landing page
            {
                return RedirectToAction("Login", "Account");
            }

            // landing page for admin
            if (User.IsInRole(AppRoles.Admin))
            {
                return RedirectToAction("Dashboard", "Admin");
            }

            // landing page for moderator
            if (User.IsInRole(AppRoles.Moderator))
            {
                return RedirectToAction("Dashboard", "Moderation");
            }

            // regular users start at their fridge
            return RedirectToAction("Index", "Inventory");
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }

    }
}
