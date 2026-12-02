using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using FoodManagementProject.Models;
using FoodManagementProject.Controllers;
using Microsoft.AspNetCore.Authorization;
using FoodManagementProject.Services;

[Authorize(Roles = AppRoles.Regular)]
public class InventoryController : HouseholdControllerBase
{
    private readonly FoodManagementDbContext _context;

    public InventoryController(FoodManagementDbContext context)
    {
        _context = context;
    }

    // get inventory
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        // retrieving the household's batches, including the ingredient, category, and unit
        var batches = await _context.InventoryBatches.AsNoTracking().Where(b => b.HouseholdId == HouseholdId).Include(b => b.Ingredient).ThenInclude(i => i.Category).Include(b => b.Unit).ToListAsync();

        var today = DateOnly.FromDateTime(DateTime.Today);
        var model = InventoryViewBuilder.Build(batches, today);

        // the household header - a personal fridge or a shared fridge and how many members
        var household = await _context.Households.AsNoTracking().Where(h => h.HouseholdId == HouseholdId).Select(h => new { h.HouseholdName, Shared = h.PersonalUserId == null }).FirstAsync();

        model.IsShared = household.Shared;
        model.HouseholdName = household.Shared ? household.HouseholdName : "Personal fridge";
        model.MemberCount = await _context.HouseholdMembers.CountAsync(m => m.HouseholdId == HouseholdId);

        return View(model);
    }

    // this method will help load the ingredients into the searchable checklist
    [HttpGet]
    public async Task<IActionResult> Add(string? search)
    {
        var ingredients = _context.Ingredients.Include(i => i.Category).AsQueryable(); // we want the category also to be visible

        if (!string.IsNullOrWhiteSpace(search)) // if not search is not empty
        {
            search = IngredientNormalizer.Normalize(search);

            ingredients = ingredients.Where(i => i.IngredientNameNormalized.Contains(search) || EF.Functions.TrigramsSimilarity(i.IngredientNameNormalized, search) >= 0.17).
                OrderByDescending(i => EF.Functions.TrigramsSimilarity(i.IngredientNameNormalized, search)); // either contains the search or is close to the search; threshold was chosen based on trial and error
                                                                                                             // the results are then sorted by their similarity score
        }
        else
        {
            ingredients = ingredients.OrderBy(i => i.IngredientName); // if search is empty, the ingredients are sorted alphabetically by name
        }

        ViewData["Search"] = search; // pass the search to the view under "Search"
        return View(await ingredients.ToListAsync()); // execute and display on the page
    }

    [HttpPost]
    [ValidateAntiForgeryToken] // to prevent possible malicious intentions
    public async Task<IActionResult> Review(int[] selectedIngredientIds)
    {
        // if no selected ingredients, returning to Add
        if (selectedIngredientIds.Length == 0)
        {
            return RedirectToAction(nameof(Add));
        }

        // receive the Ids and remove duplicates
        var selectedIds = selectedIngredientIds.Distinct().ToArray();

        // retrieving the corresponding ingredients from the database
        var ingredients = await _context.Ingredients.Where(i => selectedIds.Contains(i.IngredientId))
            .OrderBy(i => i.IngredientName).ToListAsync();

        // checks if all ingredients are available, returns an error if something is missing
        if (ingredients.Count != selectedIds.Length)
        {
            return BadRequest("One or more ingredients no longer exist.");
        }


        var model = new InventoryReviewViewModel
        {
            // creating one review item per ingredient
            Items = ingredients.Select(i => new InventoryReviewItemViewModel { IngredientId = i.IngredientId, IngredientName = i.IngredientName }).ToList(),

            // loading the units from the dropdown
            AvailableUnits = await _context.Units.OrderBy(u => u.UnitName).ToListAsync()
        };

        return View(model);

    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(InventoryReviewViewModel model)
    {
        //if no items are submitted, return to the add ingredients page
        if (model.Items.Count == 0)
        {
            return RedirectToAction(nameof(Add));
        }

        var ingredientIds = model.Items.Select(item => item.IngredientId).Distinct().ToArray();

        var ingredients = await _context.Ingredients.Where(i => ingredientIds.Contains(i.IngredientId)).ToDictionaryAsync(i => i.IngredientId);

        model.AvailableUnits = await _context.Units.OrderBy(u => u.UnitName).ToListAsync();

        if (ingredientIds.Length != model.Items.Count)
        {
            ModelState.AddModelError("", "An ingredient was submitted more than once.");
        }

        // VALIDATION LOOP 
        // repeated in the edit action adn the shopping list; these rules should be in a separate file for future development
        for (int i = 0; i < model.Items.Count; i++)
        {
            var item = model.Items[i];

            if (!ingredients.TryGetValue(item.IngredientId, out var ingredient))
            {
                ModelState.AddModelError("", "A selected ingredient no longer exists.");
                continue;
            }

            // using the name from the database
            item.IngredientName = ingredient.IngredientName;

            // if quantity is input and is below 0, an error is displayed
            if (item.Quantity.HasValue && item.Quantity.Value <= 0)
            {
                ModelState.AddModelError($"Items[{i}].Quantity", $"Quantity for {item.IngredientName} must be greater than zero.");
            }

            // quantity above the requirement, an error is displayed
            if (item.Quantity.HasValue && (item.Quantity.Value > 99999999.99m || decimal.Round(item.Quantity.Value, 2) != item.Quantity.Value))
            {
                ModelState.AddModelError($"Items[{i}].Quantity", $"For {item.IngredientName}, use at most two decimal places and a quantity no greater than 99,999,999.99.");
            }

            //if either quantity or unit are not present, an error is displayed
            if (item.Quantity.HasValue != item.UnitId.HasValue)
            {
                ModelState.AddModelError($"Items[{i}].Quantity", $"For {item.IngredientName}, enter both quantity and unit, or leave both empty.");
            }

            if (item.UnitId.HasValue)
            {
                var unit = model.AvailableUnits.FirstOrDefault(u => u.UnitId == item.UnitId.Value);

                if (unit == null)
                {
                    ModelState.AddModelError($"Items[{i}].UnitId", $"Choose a valid unit for {item.IngredientName}.");
                }
                else if (unit.Abbreviation == "pc" && item.Quantity.HasValue && item.Quantity.Value % 0.25m != 0)
                {
                    ModelState.AddModelError($"Items[{i}].Quantity", $"Use increments of 0.25 pieces for {item.IngredientName}.");
                }
            }
        }

        // if there are errors, Review is redisplayed, nothing is saved
        if (!ModelState.IsValid)
        {
            return View("Review", model);
        }

        var dateAdded = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified);

        // creating a new entry per submitted review item; assigning the user household
        var batches = model.Items.Select(item => new InventoryBatch
        {
            IngredientId = item.IngredientId,
            HouseholdId = HouseholdId,
            Quantity = item.Quantity,
            UnitId = item.UnitId,
            ExpirationDate = item.ExpirationDate,
            DateAdded = dateAdded
        }).ToList();

        _context.InventoryBatches.AddRange(batches);
        await _context.SaveChangesAsync();

        TempData["InventorySuccess"] = $"{batches.Count} ingredient {(batches.Count == 1 ? "batch" : "batches")} added to inventory.";

        return RedirectToAction(nameof(Index));
    }

    // opening the edit form for a batch in the user's household
    [HttpGet]
    public async Task<IActionResult> Edit(int? ingredientbatchid)
    {
        if (ingredientbatchid == null)
        {
            return NotFound();
        }

        var batch = await _context.InventoryBatches.Include(b => b.Ingredient).FirstOrDefaultAsync(b => b.IngredientBatchId == ingredientbatchid && b.HouseholdId == HouseholdId);

        if (batch == null)
        {
            return NotFound();
        }

        // preparing the information for the view so that the existing values populate the form
        var model = new InventoryEditViewModel
        {
            IngredientBatchId = batch.IngredientBatchId,
            IngredientName = batch.Ingredient.IngredientName,
            Quantity = batch.Quantity,
            UnitId = batch.UnitId,
            ExpirationDate = batch.ExpirationDate,
            AvailableUnits = await _context.Units.OrderBy(u => u.UnitName).ToListAsync()
        };


        return View(model);
    }

    // validating and saving changes
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int? ingredientbatchid, InventoryEditViewModel model)
    {
        // checking that the ID matches the ID from the form
        if (ingredientbatchid == null || ingredientbatchid != model.IngredientBatchId)
        {
            return NotFound();
        }

        var batch = await _context.InventoryBatches.Include(b => b.Ingredient).FirstOrDefaultAsync(b => b.IngredientBatchId == ingredientbatchid && b.HouseholdId == HouseholdId);

        if (batch == null)
        {
            return NotFound();
        }

        // restoring the name from the database
        model.IngredientName = batch.Ingredient.IngredientName;

        // reloading the dropdown if validation fails
        model.AvailableUnits = await _context.Units.OrderBy(u => u.UnitName).ToListAsync();

        if (model.Quantity.HasValue && model.Quantity.Value <= 0)
        {
            ModelState.AddModelError(nameof(model.Quantity), "Quantity must be greater than zero.");
        }

        if (model.Quantity.HasValue && (model.Quantity.Value > 99999999.99m || decimal.Round(model.Quantity.Value, 2) != model.Quantity.Value))
        {
            ModelState.AddModelError(nameof(model.Quantity), "Use at most two decimal places and a quantity no greater than 99,999,999.99.");
        }

        // either both or empty
        if (model.Quantity.HasValue != model.UnitId.HasValue)
        {
            ModelState.AddModelError(nameof(model.Quantity), "Enter both quantity and unit, or leave both empty.");
        }

        if (model.UnitId.HasValue)
        {
            var unit = model.AvailableUnits.FirstOrDefault(u => u.UnitId == model.UnitId.Value);
            if (unit == null)
            {
                ModelState.AddModelError(nameof(model.UnitId), "Choose a valid unit.");
            }
            else if (unit.Abbreviation == "pc" && model.Quantity.HasValue && model.Quantity.Value % 0.25m != 0)
            {
                // quantities for pieces have a 0.25 increment rule (for now at least, logic to be changed in the future development)
                ModelState.AddModelError(nameof(model.Quantity), "Use increments of 0.25 pieces.");
            }
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        batch.Quantity = model.Quantity;
        batch.UnitId = model.UnitId;
        batch.ExpirationDate = model.ExpirationDate;

        await _context.SaveChangesAsync();
        return RedirectToAction(nameof(Index));
    }

    // showing the deletion confirmation page
    [HttpGet]
    public async Task<IActionResult> Delete(int? ingredientbatchid)
    {
        if (ingredientbatchid == null)
        {
            return NotFound();
        }

        // finding the batch in the user's household and loading the ingredient and unit info
        var batch = await _context.InventoryBatches.Include(b => b.Ingredient).Include(b => b.Unit)
            .FirstOrDefaultAsync(b => b.IngredientBatchId == ingredientbatchid.Value && b.HouseholdId == HouseholdId); // prevents if someone is changing the ID in the url

        if (batch == null)
        {
            return NotFound();
        }

        return View(batch);
    }


    // deleting the batch after confirmation is submitted
    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int? ingredientbatchid)
    {

        if (ingredientbatchid == null)
        {
            return NotFound();
        }

        var batch = await _context.InventoryBatches.FirstOrDefaultAsync(b => b.IngredientBatchId == ingredientbatchid.Value && b.HouseholdId == HouseholdId); // prevents if someone is changing the ID in the url
        if (batch == null)
        {
            return NotFound();
        }

        _context.InventoryBatches.Remove(batch);
        await _context.SaveChangesAsync();

        return RedirectToAction(nameof(Index));
    }

    //adding the selected ingredients to the household's shopping list
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddToShoppingList(int[] ingredientIds)
    {
        if (ingredientIds == null || ingredientIds.Length == 0)
        {
            return RedirectToAction(nameof(Index));
        }

        var ids = ingredientIds.Distinct().ToArray();

        // only the ingredients that really are in the household's inventory
        var inInventory = await _context.InventoryBatches.Where(b => b.HouseholdId == HouseholdId && ids.Contains(b.IngredientId)) // prevents if someone is changing the ID in the url
            .Select(b => b.IngredientId).Distinct().ToListAsync();

        // as the shopping list keeps one active row per ingredient, duplicate inputs are skipped
        var alreadyListed = await _context.ShoppingListItems.Where(i => i.HouseholdId == HouseholdId && !i.IsPurchased && ids.Contains(i.IngredientId)).Select(i => i.IngredientId).ToListAsync();

        var toAdd = inInventory.Except(alreadyListed).ToList();
        var dateAdded = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified);

        _context.ShoppingListItems.AddRange(toAdd.Select(id => new ShoppingListItem
        {
            HouseholdId = HouseholdId,
            IngredientId = id,
            IsPurchased = false,
            ItemSource = "manual",
            DateAdded = dateAdded
        }));

        await _context.SaveChangesAsync();

        var skipped = inInventory.Count - toAdd.Count;
        var message = $"{toAdd.Count} {(toAdd.Count == 1 ? "ingredient" : "ingredients")} added to the shopping list.";

        if (skipped > 0)
        {
            message += $" {skipped} {(skipped == 1 ? "was" : "were")} already on it.";
        }

        TempData["InventoryMessage"] = message;
        return RedirectToAction(nameof(Index));
    }

    // removing the selected ingredients, with all their batches, from the inventory
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveIngredients(int[] ingredientIds)
    {
        if (ingredientIds == null || ingredientIds.Length == 0)
        {
            return RedirectToAction(nameof(Index));
        }

        var ids = ingredientIds.Distinct().ToArray();

        var removed = await _context.InventoryBatches.Where(b => b.HouseholdId == HouseholdId && ids.Contains(b.IngredientId)).ExecuteDeleteAsync(); // removes all batches of a selected ingredient directly in the database

        TempData["InventoryMessage"] = $"{removed} {(removed == 1 ? "batch" : "batches")} removed from the inventory.";
        return RedirectToAction(nameof(Index));
    }
}
