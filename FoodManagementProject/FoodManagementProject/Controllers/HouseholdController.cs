using FoodManagementProject.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using FoodManagementProject.Services;

namespace FoodManagementProject.Controllers
{
    [Authorize(Roles = AppRoles.Regular)]
    public class HouseholdController : HouseholdControllerBase // HouseholdId and UserId come from HouseholdControllerBase
    {
        private readonly FoodManagementDbContext _context;
        private readonly HouseholdService _households;
        private const string CodeAlphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789"; // capitals and digits only; codes are not case-sensitive
        public HouseholdController(FoodManagementDbContext context, HouseholdService households)
        {
            _context = context;
            _households = households;
        }

        private static DateTime Now => DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified);

        //true when the user is in a shared household rather than a personal one
        private Task<bool> InSharedHouseholdAsync()
        {
            return _context.Households.AnyAsync(h => h.HouseholdId == HouseholdId && h.PersonalUserId == null);
        }

        private async Task<HouseholdIndexViewModel> BuildModelAsync()
        {
            var household = await _context.Households.FirstAsync(h => h.HouseholdId == HouseholdId);
            var members = await _context.HouseholdMembers.Where(m => m.HouseholdId == HouseholdId).Include(m => m.User).OrderBy(m => m.DateJoined).ToListAsync();

            var isShared = household.PersonalUserId == null;
            var now = Now;

            var invite = isShared ? await _context.HouseholdInvites.Where(i => i.HouseholdId == HouseholdId && i.ExpiresAt > now).OrderByDescending(i => i.DateCreated).FirstOrDefaultAsync() : null;

            var personalInventoryCount = household.PersonalUserId != null ? await _context.InventoryBatches.CountAsync(b => b.HouseholdId == HouseholdId) : 0;

            return new HouseholdIndexViewModel
            {
                HouseholdName = household.HouseholdName,
                IsShared = isShared,
                Members = members,
                ActiveCode = invite?.Code,
                CodeExpiresAt = invite?.ExpiresAt,
                PersonalInventoryCount = personalInventoryCount,
                CurrentUserId = UserId,
                IsOwner = isShared && members.Any(m => m.UserId == UserId && m.HouseholdRole == "owner") // checking if the user is the owner
            };
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            return View(await BuildModelAsync());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind(Prefix = "Create")] CreateHouseholdViewModel model)
        {
            // errors when creating a new household
            if (await InSharedHouseholdAsync())
            {
                TempData["HouseholdError"] = "Leave your current household before creating a new one.";
                return RedirectToAction(nameof(Index));
            }

            if (!ModelState.IsValid)
            {
                TempData["HouseholdError"] = "Enter a household name (up to 100 characters).";
                return RedirectToAction(nameof(Index));
            }

            var personalHouseholdId = HouseholdId;

            await using var transaction = await _context.Database.BeginTransactionAsync();

            //creating the new household
            var household = new Household
            {
                HouseholdName = model.Name.Trim(),
                DateCreated = Now,
                PersonalUserId = null //marks a shared household
            };
            _context.Households.Add(household);
            await _context.SaveChangesAsync();

            //moving the membership row to the new household
            var membership = await _context.HouseholdMembers.FirstAsync(m => m.UserId == UserId);
            membership.HouseholdId = household.HouseholdId;
            membership.HouseholdRole = "owner"; 
            membership.DateJoined = Now;
            await _context.SaveChangesAsync();

            var copiedCount = 0;

            if (model.CopyInventory) // copied, not moved 
            {
                var personalBatches = await _context.InventoryBatches.AsNoTracking().Where(b => b.HouseholdId == personalHouseholdId).ToListAsync();

                var copies = personalBatches.Select(b => new InventoryBatch
                {
                    IngredientId = b.IngredientId,
                    HouseholdId = household.HouseholdId,
                    UnitId = b.UnitId,
                    Quantity = b.Quantity,
                    ExpirationDate = b.ExpirationDate,
                    DateAdded = Now
                }).ToList();

                _context.InventoryBatches.AddRange(copies);
                await _context.SaveChangesAsync();
                copiedCount = copies.Count;
            }

            await transaction.CommitAsync();

            TempData["HouseholdMessage"] = copiedCount > 0 ? $"Household created with {copiedCount} ingredient {(copiedCount == 1 ? "batch" : "batches")} copied from your personal inventory." : "Household created."; //success messages
            return RedirectToAction(nameof(Index));
        }

        // when leaving a shared household, the user returns to the personal one
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Leave(bool confirmDelete)
        {
            //the user can't leave their personal household
            if (!await InSharedHouseholdAsync())
            {
                TempData["HouseholdError"] = "You are already using your personal household.";
                return RedirectToAction(nameof(Index));
            }

            var isLastMember = !await _context.HouseholdMembers.AnyAsync(m => m.HouseholdId == HouseholdId && m.UserId != UserId);
            if (isLastMember && !confirmDelete)
            {
                TempData["HouseholdError"] = "You are the last member, so leaving would delete this household. Try again and confirm the warning.";
                return RedirectToAction(nameof(Index));
            }

            await using var transaction = await _context.Database.BeginTransactionAsync();

            await _households.LeaveSharedHouseholdAsync(UserId);
            await transaction.CommitAsync();

            TempData["HouseholdMessage"] = "You left the household and returned to your personal fridge.";

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RemoveMember(int memberUserId)
        {
            // only the owner can remove members
            var isOwner = await _context.HouseholdMembers.AnyAsync(m => m.UserId == UserId && m.HouseholdId == HouseholdId && m.HouseholdRole == "owner");

            if (!isOwner || !await InSharedHouseholdAsync())
            {
                TempData["HouseholdError"] = "Only the owner of a shared household can remove members.";
                return RedirectToAction(nameof(Index));
            }

            // owner cannot remove themselves the same way they would remove a member, they have to use the leave button
            if (memberUserId == UserId)
            {
                TempData["HouseholdError"] = "Use \"Leave household\" to remove yourself from the household.";
                return RedirectToAction(nameof(Index));
            }

            // the member they wish to remove should be part of the household
            var member = await _context.HouseholdMembers.Include(m => m.User).FirstOrDefaultAsync(m => m.UserId == memberUserId && m.HouseholdId == HouseholdId);

            if (member == null)
            {
                TempData["HouseholdError"] = "This person is not a member of this household.";
                return RedirectToAction(nameof(Index));
            }

            if (member.HouseholdRole == "owner")
            {
                TempData["HouseholdError"] = "The owner can't be removed.";
                return RedirectToAction(nameof(Index));
            }

            // after removal, the user is returned to their personal inventory
            var personalHouseholdId = await _context.Households.Where(h => h.PersonalUserId == memberUserId).Select(h => h.HouseholdId).FirstOrDefaultAsync();

            if (personalHouseholdId == 0)
            {
                TempData["HouseholdError"] = "The member's personal household could not be found.";
                return RedirectToAction(nameof(Index));
            }

            await using var transaction = await _context.Database.BeginTransactionAsync();

            // transferring the user to their personal inventory
            member.HouseholdId = personalHouseholdId;
            member.HouseholdRole = "owner";
            member.DateJoined = Now;
            await _context.SaveChangesAsync();

            // the current code is deleted so a member can't join again
            await _context.HouseholdInvites.Where(i => i.HouseholdId == HouseholdId).ExecuteDeleteAsync();
            await transaction.CommitAsync();

            TempData["HouseholdMessage"] = $"{member.User.DisplayName} was removed from the household. Create a new invite code if one is needed.";
            return RedirectToAction(nameof(Index));
        }

        // generating the invite code
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> GenerateInvite()
        {
            if (!await InSharedHouseholdAsync())
            {
                TempData["HouseholdError"] = "Create or join a shared household first.";
                return RedirectToAction(nameof(Index));
            }

            await using var transaction = await _context.Database.BeginTransactionAsync();

            // one code per household, old one expires after 7 days
            await _context.HouseholdInvites.Where(i => i.HouseholdId == HouseholdId).ExecuteDeleteAsync();

            _context.HouseholdInvites.Add(new HouseholdInvite
            {
                HouseholdId = HouseholdId,
                CreatedBy = UserId,
                Code = RandomNumberGenerator.GetString(CodeAlphabet, 8), // code is randomly generated using the previously set characters
                DateCreated = Now,
                ExpiresAt = Now.AddDays(7)
            });

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            return RedirectToAction(nameof(Index));
        }

        // joining a household using the invite code
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Join([Bind(Prefix = "Join")] JoinHouseholdViewModel model)
        {
            // allowing only one household per user, a member of a shared household must leave it before joining another
            if (await InSharedHouseholdAsync())
            {
                TempData["HouseholdError"] = "Leave your current household before joining another one.";
                return RedirectToAction(nameof(Index));
            }

            var code = (model.Code ?? string.Empty).Trim().ToUpperInvariant();
            var now = Now;

            var invite = await _context.HouseholdInvites.FirstOrDefaultAsync(i => i.Code == code && i.ExpiresAt > now);

            // error message for unknown or expired codes
            if (!ModelState.IsValid || invite == null)
            {
                TempData["HouseholdError"] = "Invalid or expired invite code.";
                return RedirectToAction(nameof(Index));
            }

            // the user's membership role is moved, their personal household remains untouched
            var membership = await _context.HouseholdMembers.FirstAsync(m => m.UserId == UserId);
            membership.HouseholdId = invite.HouseholdId;
            membership.HouseholdRole = "member";
            membership.DateJoined = now;
            await _context.SaveChangesAsync();

            TempData["HouseholdMessage"] = "You joined the household. You now see its shared inventory and shopping list.";
            return RedirectToAction(nameof(Index));
        }

        //the owner can transfer ownership; in doing so they become a regular member
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> TransferOwnership(int memberUserId)
        {
            var ownerMembership = await _context.HouseholdMembers.FirstOrDefaultAsync(m => m.UserId == UserId && m.HouseholdId == HouseholdId && m.HouseholdRole == "owner");

            if (ownerMembership == null || !await InSharedHouseholdAsync())
            {
                TempData["HouseholdError"] = "Only the owner of this household can transfer ownership.";
                return RedirectToAction(nameof(Index));
            }

            if (memberUserId == UserId)
            {
                TempData["HouseholdError"] = "You already own this household.";
                return RedirectToAction(nameof(Index));
            }

            var newOwner = await _context.HouseholdMembers.Include(m => m.User).FirstOrDefaultAsync(m => m.UserId == memberUserId && m.HouseholdId == HouseholdId);

            if (newOwner == null)
            {
                TempData["HouseholdError"] = "That person is not a member of this household.";
                return RedirectToAction(nameof(Index));
            }

            await using var transaction = await _context.Database.BeginTransactionAsync();

            //two separate saves, so the household never has two owners at the same time
            ownerMembership.HouseholdRole = "member";
            await _context.SaveChangesAsync();

            newOwner.HouseholdRole = "owner";
            await _context.SaveChangesAsync();

            await transaction.CommitAsync();

            TempData["HouseholdMessage"] = $"{newOwner.User.DisplayName} is now the owner of this household. You are a regular member.";
            return RedirectToAction(nameof(Index));
        }
    }
}
