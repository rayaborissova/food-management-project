using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using FoodManagementProject.Models;
using FoodManagementProject.Controllers;
using Microsoft.AspNetCore.Authorization;
using FoodManagementProject.Services;

[Authorize(Roles = AppRoles.Regular)]
public class ShoppingListController : HouseholdControllerBase
{
    private readonly FoodManagementDbContext _context;

    public ShoppingListController(FoodManagementDbContext context)
    {
        _context = context;
    }

    // for writing amounts like "200 ml" in the messages that compare what the user wanted with whats already on the list
    private static string Amount(decimal? quantity, Unit? unit)
    {
        return quantity.HasValue ? $"{quantity.Value:0.##} {unit?.UnitName}".Trim() : "no amount";
    }

    // GET: SHOPPINGLISTITEMS
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var items = await _context.ShoppingListItems.Where(item => item.HouseholdId == HouseholdId && !item.IsPurchased).
            Include(item => item.Ingredient).ThenInclude(ingredient => ingredient.Category). // to make shopping more effective
            Include(item => item.Unit).OrderBy(item => item.Ingredient.Category.CategoryName).ThenBy(item => item.Ingredient.IngredientName).ToListAsync();


        return View(items);
    }

    [HttpGet]
    public async Task<IActionResult> Add(string? search)
    {
        // load category names as well
        var ingredients = _context.Ingredients.Include(ingredient => ingredient.Category).AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            search = IngredientNormalizer.Normalize(search);
            // same fuzzy search as the inventory search
            ingredients = ingredients.Where(ingredient => ingredient.IngredientNameNormalized.Contains(search) || EF.Functions.TrigramsSimilarity(ingredient.IngredientNameNormalized, search) >= 0.17).OrderByDescending(ingredient => EF.Functions.TrigramsSimilarity(ingredient.IngredientNameNormalized, search)).ThenBy(ingredient => ingredient.IngredientName);
        }
        else
        {
            ingredients = ingredients.OrderBy(ingredient => ingredient.IngredientName);
        }

        ViewData["Search"] = search;

        return View(await ingredients.ToListAsync());

    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Review(int[] selectedIngredientIds)
    {
        if (selectedIngredientIds == null || selectedIngredientIds.Length == 0)
        {
            return RedirectToAction(nameof(Add));
        }

        //removing repeated ids
        var ingredientIds = selectedIngredientIds.Distinct().ToArray();

        //retrieving ingredients from database
        var ingredients = await _context.Ingredients.Where(ingredient => ingredientIds.Contains(ingredient.IngredientId)).OrderBy(ingredient => ingredient.IngredientName).ToListAsync();

        if (ingredients.Count != ingredientIds.Length)
        {
            return BadRequest("One or more selected ingredients could not be found.");
        }

        var model = new ShoppingListReviewViewModel
        {
            Items = ingredients.Select(ingredient => new ShoppingListReviewItemViewModel
            {
                IngredientId = ingredient.IngredientId,
                IngredientName = ingredient.IngredientName
            }).ToList(),
            AvailableUnits = await _context.Units.OrderBy(unit => unit.UnitName).ToListAsync()
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(ShoppingListReviewViewModel model)
    {
        if (model.Items.Count == 0)
        {
            return RedirectToAction(nameof(Add));
        }

        var ingredientIds = model.Items.Select(item => item.IngredientId).Distinct().ToArray();

        var ingredients = await _context.Ingredients.Where(ingredient => ingredientIds.Contains(ingredient.IngredientId)).ToDictionaryAsync(ingredient => ingredient.IngredientId);

        model.AvailableUnits = await _context.Units.OrderBy(unit => unit.UnitName).ToListAsync();

        if (ingredientIds.Length != model.Items.Count)
        {
            ModelState.AddModelError("", "An ingredient was submitted more than once.");
        }

        for (int i = 0; i < model.Items.Count; i++)
        {
            var item = model.Items[i];
            if (!ingredients.TryGetValue(item.IngredientId, out var ingredient))
            {
                ModelState.AddModelError("", "A selected ingredient no longer exists.");
                continue;
            }

            item.IngredientName = ingredient.IngredientName;

            if (item.Quantity.HasValue)
            {
                if (item.Quantity.Value <= 0)
                {
                    ModelState.AddModelError($"Items[{i}].Quantity", $"Quantity for {(item.IngredientName)} must be greater than zero.");
                }

                if (item.Quantity.Value > 99999999.99m || decimal.Round(item.Quantity.Value, 2) != item.Quantity.Value)
                {
                    ModelState.AddModelError($"Items[{i}].Quantity", $"For {(item.IngredientName)}, use at most two decimal places and a quantity no greater than 99,999,999.99.");
                }
            }

            if (item.Quantity.HasValue != item.UnitId.HasValue)
            {
                ModelState.AddModelError($"Items[{i}].Quantity", $"For {(item.IngredientName)}, enter both quantity and unit, or leave both empty.");
            }
            if (item.UnitId.HasValue)
            {
                var unit = model.AvailableUnits.FirstOrDefault(unit => unit.UnitId == item.UnitId.Value);

                if (unit == null)
                {
                    ModelState.AddModelError($"Items[{i}].UnitId", "Choose a valid unit.");
                }
                else if (unit.Abbreviation == "pc" && item.Quantity.HasValue && item.Quantity.Value % 0.25m != 0) // to be changed in future development
                {
                    ModelState.AddModelError($"Items[{i}].Quantity", $"Use increments of 0.25 pieces for {item.IngredientName}.");
                }
            }

        }

        if (!ModelState.IsValid)
        {
            return View("Review", model);
        }

        // rule: a missing amount is filled in, an existing amount doesn't get overwritten, difference is reported in a message
        var listed = (await _context.ShoppingListItems.Include(i => i.Unit).Where(i => i.HouseholdId == HouseholdId && !i.IsPurchased && ingredientIds.Contains(i.IngredientId)).ToListAsync())
            .GroupBy(i => i.IngredientId).ToDictionary(g => g.Key, g => g.First()); // the database doesn't stop duplicates, avoids a crash if a duplicate exists

        var units = model.AvailableUnits.ToDictionary(u => u.UnitId);

        var dateAdded = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified); // EF knows this column is "timestamp without timezone", only accepts a date with no timezone label
        var added = 0;
        var filled = 0;
        var differences = new List<string>();

        foreach (var item in model.Items)
        {
            if (!listed.TryGetValue(item.IngredientId, out var existing))
            {
                _context.ShoppingListItems.Add(new ShoppingListItem
                {
                    HouseholdId = HouseholdId,
                    IngredientId = item.IngredientId,
                    Quantity = item.Quantity,
                    UnitId = item.UnitId,
                    IsPurchased = false,
                    ItemSource = "manual",
                    DateAdded = dateAdded
                });
                added++;
            }
            else if (!existing.Quantity.HasValue && item.Quantity.HasValue)
            {
                // filling in
                existing.Quantity = item.Quantity;
                existing.UnitId = item.UnitId;
                filled++;
            }
            else if (item.Quantity.HasValue && (existing.Quantity != item.Quantity || existing.UnitId != item.UnitId))
            {
                var unit = item.UnitId.HasValue && units.TryGetValue(item.UnitId.Value, out var u) ? u : null;
                differences.Add($"{item.IngredientName} (wanted {Amount(item.Quantity, unit)}, list has {Amount(existing.Quantity, existing.Unit)})");
            }
        }

        await _context.SaveChangesAsync();

        var parts = new List<string>();

        if (added > 0) parts.Add($"{added} {(added == 1 ? "item" : "items")} added.");
        if (filled > 0) parts.Add($"{filled} {(filled == 1 ? "item" : "items")} already on the list now {(filled == 1 ? "has" : "have")} the amount you entered.");
        if (differences.Count > 0) parts.Add("Already on your list with a different amount: " + string.Join("; ", differences) + ". Edit them below if needed.");

        TempData["ShoppingListSuccess"] = parts.Count > 0 ? string.Join(" ", parts) : "Everything was already on your shopping list.";

        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int? id)
    {
        if (id == null)
        {
            return NotFound();
        }

        var item = await _context.ShoppingListItems.Include(item => item.Ingredient).
            FirstOrDefaultAsync(item => item.ShoppingListItemId == id.Value && item.HouseholdId == HouseholdId && !item.IsPurchased);

        if (item == null)
        {
            return NotFound();
        }

        var model = new ShoppingListEditViewModel
        {
            ShoppingListItemId = item.ShoppingListItemId,
            IngredientName = item.Ingredient.IngredientName,
            Quantity = item.Quantity,
            UnitId = item.UnitId,
            AvailableUnits = await _context.Units.OrderBy(unit => unit.UnitName).ToListAsync()
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int? id, ShoppingListEditViewModel model)
    {
        if (id == null || id.Value != model.ShoppingListItemId)
        {
            return NotFound();
        }

        var item = await _context.ShoppingListItems.Include(entry => entry.Ingredient).FirstOrDefaultAsync(entry => entry.ShoppingListItemId == id.Value && entry.HouseholdId == HouseholdId && !entry.IsPurchased);

        if (item == null)
        {
            return NotFound();
        }

        model.IngredientName = item.Ingredient.IngredientName;
        model.AvailableUnits = await _context.Units.OrderBy(unit => unit.UnitName).ToListAsync();

        if (model.Quantity.HasValue)
        {
            if (model.Quantity.Value <= 0)
            {
                ModelState.AddModelError(nameof(model.Quantity), "Quantity must be greater than zero.");
            }

            if (model.Quantity.Value > 99999999.99m || decimal.Round(model.Quantity.Value, 2) != model.Quantity.Value)
            {
                ModelState.AddModelError(nameof(model.Quantity), "Use at most two decimal places and a quantity no greater than 99,999,999.99.");
            }
        }

        if (model.Quantity.HasValue != model.UnitId.HasValue)
        {
            ModelState.AddModelError(nameof(model.Quantity), "Enter both quantity and unit, or leave both empty.");
        }

        if (model.UnitId.HasValue)
        {
            var unit = model.AvailableUnits.FirstOrDefault(unit => unit.UnitId == model.UnitId.Value);

            if (unit == null)
            {
                ModelState.AddModelError(nameof(model.UnitId), "Choose a valid unit.");
            }
            else if (unit.Abbreviation == "pc" && model.Quantity.HasValue && model.Quantity.Value % 0.25m != 0)
            {
                ModelState.AddModelError(nameof(model.Quantity), "Use increments of 0.25 pieces.");
            }
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        item.Quantity = model.Quantity;
        item.UnitId = model.UnitId;

        await _context.SaveChangesAsync();

        TempData["ShoppingListEditSuccess"] = "Shopping list item updated.";

        return RedirectToAction(nameof(Index));
    }

    // a quick way to add to fridge using the list's amounts; EditPurchase and SavePurchase are for changing amounts or editing expiry dates first
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddAsListed(int[] purchasedItemIds)
    {
        if (purchasedItemIds == null || purchasedItemIds.Length == 0)
        {
            return RedirectToAction(nameof(Index));
        }

        var itemIds = purchasedItemIds.Distinct().ToArray();

        var items = await _context.ShoppingListItems.Where(item => itemIds
        .Contains(item.ShoppingListItemId) && item.HouseholdId == HouseholdId && !item.IsPurchased).ToListAsync();

        if (items.Count != itemIds.Length)
        {
            return BadRequest("One or more selected entries are no longer available. Return to the shopping list and refresh.");
        }

        var dateAdded = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified);

        foreach (var item in items)
        {
            var batch = new InventoryBatch
            {
                IngredientId = item.IngredientId,
                HouseholdId = item.HouseholdId,
                Quantity = item.Quantity,
                UnitId = item.UnitId,
                ExpirationDate = null,
                DateAdded = dateAdded
            };

            _context.InventoryBatches.Add(batch);

            //marking as completed, no longer to be displayed; instead of deleting them, possible foundation for implementing history of purchases in the future
            item.IsPurchased = true;
        }

        await _context.SaveChangesAsync();

        TempData["InventoryPurchaseSuccess"] = $"{items.Count} purchased {(items.Count == 1 ? "item" : "items")} added to inventory.";

        return RedirectToAction("Index", "Inventory");
    }

    // opening the editable details for the selected purchases

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditPurchase(int[] purchasedItemIds)
    {
        if (purchasedItemIds == null || purchasedItemIds.Length == 0)
        {
            return RedirectToAction(nameof(Index));
        }

        var itemIds = purchasedItemIds.Distinct().ToArray();

        var items = await _context.ShoppingListItems.Include(item => item.Ingredient).Include(item => item.Unit).
            Where(item => itemIds.Contains(item.ShoppingListItemId) && item.HouseholdId == HouseholdId && !item.IsPurchased).OrderBy(item => item.Ingredient.IngredientName).ToListAsync();

        if (items.Count != itemIds.Length)
        {
            return BadRequest("One or more shopping list entries are no longer available.");
        }

        var model = new ShoppingListPurchaseViewModel
        {
            Items = items.Select(item => new ShoppingListPurchaseItemViewModel
            {
                ShoppingListItemId = item.ShoppingListItemId,
                IngredientName = item.Ingredient.IngredientName,
                Quantity = item.Quantity,
                UnitId = item.UnitId,
                UnitName = item.Unit?.UnitName ?? "Not specified"
            }).ToList(),
            AvailableUnits = await _context.Units.OrderBy(unit => unit.UnitName).ToListAsync()
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SavePurchase(ShoppingListPurchaseViewModel model)
    {
        if (model.Items.Count == 0)
        {
            return RedirectToAction(nameof(Index));
        }

        var itemIds = model.Items.Select(row => row.ShoppingListItemId).Distinct().ToArray();

        if (itemIds.Length != model.Items.Count)
        {
            ModelState.AddModelError("", "A shopping list entry was submitted more than once.");
        }

        var entries = await _context.ShoppingListItems.Include(e => e.Ingredient).Where(e => itemIds.
        Contains(e.ShoppingListItemId) && e.HouseholdId == HouseholdId && !e.IsPurchased).ToDictionaryAsync(e => e.ShoppingListItemId); // bought items can't be edited or removed from the list

        if (entries.Count != itemIds.Length)
        {
            return BadRequest("One or more selected entries are no longer available. Return to the shopping list and refresh.");
        }

        model.AvailableUnits = await _context.Units.OrderBy(unit => unit.UnitName).ToListAsync();

        for (int i = 0; i < model.Items.Count; i++)
        {
            var row = model.Items[i];
            var entry = entries[row.ShoppingListItemId];

            row.IngredientName = entry.Ingredient.IngredientName;

            if (row.Quantity.HasValue)
            {
                if (row.Quantity.Value <= 0)
                {
                    ModelState.AddModelError($"Items[{i}].Quantity", "Quantity must be greater than zero.");
                }
                if (row.Quantity.Value > 99999999.99m || decimal.Round(row.Quantity.Value, 2) != row.Quantity.Value)
                {
                    ModelState.AddModelError($"Items[{i}].Quantity", "Use at most two decimal places and a quantity no greater than 99,999,999.99.");
                }

            }
            if (row.Quantity.HasValue != row.UnitId.HasValue)
            {
                ModelState.AddModelError($"Items[{i}].Quantity", "Enter both quantity and unit, or leave both empty.");
            }

            if (row.UnitId.HasValue)
            {
                var unit = model.AvailableUnits.FirstOrDefault(unit => unit.UnitId == row.UnitId.Value);

                if (unit == null)
                {
                    ModelState.AddModelError($"Items[{i}].UnitId", "Choose a valid unit.");
                }
                else if (unit.Abbreviation == "pc" && row.Quantity.HasValue && row.Quantity.Value % 0.25m != 0) // to be changed in future development
                {
                    ModelState.AddModelError($"Items[{i}].Quantity", "Use increments of 0.25 pieces.");
                }
            }

        }

        if (!ModelState.IsValid)
        {
            return View("EditPurchase", model);
        }

        var dateAdded = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified);

        foreach (var row in model.Items)
        {
            var entry = entries[row.ShoppingListItemId];
            var batch = new InventoryBatch
            {
                IngredientId = entry.IngredientId,
                HouseholdId = entry.HouseholdId,

                // using the ones entered from the form
                Quantity = row.Quantity,
                UnitId = row.UnitId,
                ExpirationDate = row.ExpirationDate,
                DateAdded = dateAdded
            };

            _context.InventoryBatches.Add(batch);

            entry.IsPurchased = true;
        }

        await _context.SaveChangesAsync();

        TempData["InventoryPurchaseSuccess"] = $"{model.Items.Count} purchased {(model.Items.Count == 1 ? "item" : "items")} added to inventory.";

        return RedirectToAction("Index", "Inventory");
    }

    // GET: SHOPPINGLISTITEMS/Delete/5
    [HttpGet]
    public async Task<IActionResult> Delete(int? id)
    {
        if (id == null)
        {
            return NotFound();
        }

        var item = await _context.ShoppingListItems.Include(e => e.Ingredient).Include(e => e.Unit)
            .FirstOrDefaultAsync(e => e.ShoppingListItemId == id.Value && e.HouseholdId == HouseholdId && !e.IsPurchased);

        if (item == null)
        {
            return NotFound();
        }

        return View(item);
    }

    // POST: SHOPPINGLISTITEMS/Delete/5
    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int? id)
    {
        if (id == null)
        {
            return NotFound();
        }

        var item = await _context.ShoppingListItems.
            FirstOrDefaultAsync(e => e.ShoppingListItemId == id.Value && e.HouseholdId == HouseholdId && !e.IsPurchased);

        if (item == null)
        {
            return NotFound();
        }

        _context.ShoppingListItems.Remove(item);

        await _context.SaveChangesAsync();

        TempData["ShoppingListDeleteSuccess"] = "Item removed from the shopping list.";

        return RedirectToAction(nameof(Index));
    }

}
