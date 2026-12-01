using FoodManagementProject.Models;
using Microsoft.EntityFrameworkCore;

namespace FoodManagementProject.Services
{
    // logic is needed by the HouseholdController (leave) and the AdminController (role change, delete, deactivate)
    public class HouseholdService
    {
        private readonly FoodManagementDbContext _context;

        public HouseholdService(FoodManagementDbContext context)
        {
            _context = context;
        }

        private static DateTime Now => DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified);

        // callers wrap this in a transaction, all steps succeed or fail together
        public async Task<bool> LeaveSharedHouseholdAsync(int userId)
        {
            var membership = await _context.HouseholdMembers.FirstOrDefaultAsync(m => m.UserId == userId);
            if (membership == null)
            {
                return false;
            }

            var leftHouseholdId = membership.HouseholdId;
            var isShared = await _context.Households.AnyAsync(h => h.HouseholdId == leftHouseholdId && h.PersonalUserId == null);
            // a personal household can't be left
            if (!isShared)
            {
                return false;
            }

            var wasOwner = membership.HouseholdRole == "owner";

            var personalHouseholdId = await _context.Households.Where(h => h.PersonalUserId == userId).Select(h => h.HouseholdId).FirstAsync();

            // the member who joined earliest becomes the owner if the owner leaves
            var successor = await _context.HouseholdMembers.Where(m => m.HouseholdId == leftHouseholdId && m.UserId != userId)
                .OrderBy(m => m.DateJoined).FirstOrDefaultAsync();

            membership.HouseholdId = personalHouseholdId; // personal household was kept, the user returns to it
            membership.HouseholdRole = "owner";
            membership.DateJoined = Now;

            // leaver is moved out of the household, no two owners at once
            await _context.SaveChangesAsync();

            if (successor != null && wasOwner)
            {
                successor.HouseholdRole = "owner";
            }

            await _context.SaveChangesAsync();

            if (successor == null)
            {
                // if nobody is left, the household is deleted, including its inventory, shopping list and invites
                await _context.Households.Where(h => h.HouseholdId == leftHouseholdId).ExecuteDeleteAsync();
            }

            return true;
        }
    }
}
