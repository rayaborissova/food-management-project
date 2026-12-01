using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using FoodManagementProject.Models;
using FoodManagementProject.Services;

namespace FoodManagementProject.Controllers
{
    [Authorize(Roles = AppRoles.Regular)]
    public class RecipesController : HouseholdControllerBase
    {
        private readonly FoodManagementDbContext _context;

        public RecipesController(FoodManagementDbContext context)
        {
            _context = context;
        }

        private static DateTime Now => DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified);

        // writing the amount as text
        private static string Amount(decimal? quantity, Unit? unit)
        {
            return quantity.HasValue ? $"{quantity.Value:0.##} {unit?.UnitName}".Trim() : "no amount";
        }

        // the ingredients this household has in its inventory right now; amounts are not compared, leaving it for future work
        private async Task<List<int>> OwnedIngredientIdsAsync()
        {
            return await _context.InventoryBatches.AsNoTracking().Where(b => b.HouseholdId == HouseholdId).Select(b => b.IngredientId).Distinct().ToListAsync();
        }

        // my recipes
        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var userId = UserId;
            var owned = await OwnedIngredientIdsAsync();

            // recipes stay with the person when they leave the household
            var recipes = await _context.Recipes.AsNoTracking().Where(r => r.AuthorId == userId).Select(r => new RecipeCardViewModel
            {
                RecipeId = r.RecipeId,
                Title = r.Title,
                AuthorName = r.Author.DisplayName,
                Visibility = r.Visibility,
                Servings = r.Servings,
                TotalMinutes = (r.PrepMinutes ?? 0) + (r.CookMinutes ?? 0),
                IngredientCount = r.Ingredients.Count,
                HaveCount = r.Ingredients.Count(i => owned.Contains(i.IngredientId)),
                DateUpdated = r.DateUpdated
            }).ToListAsync();

            recipes = recipes.OrderByDescending(r => (double)r.HaveCount / Math.Max(1, r.IngredientCount)).ThenByDescending(r => r.DateUpdated).ToList();
            return View(recipes);
        }

        // details - author's own recipes and every public one
        [HttpGet]
        public async Task<IActionResult> Details(int id)
        {
            var userId = UserId;

            // private recipes can only be accessed by the author, while public ones by everyone
            var recipe = await _context.Recipes.AsNoTracking().Include(r => r.Author).Include(r => r.Ingredients).ThenInclude(i => i.Ingredient).Include(r => r.Ingredients).ThenInclude(r => r.Unit)
                .FirstOrDefaultAsync(r => r.RecipeId == id && (r.AuthorId == userId || r.Visibility == RecipeVisibilities.Public));

            if (recipe == null)
            {
                return NotFound();
            }

            var model = new RecipeDetailsViewModel
            {
                Recipe = recipe,
                IsAuthor = recipe.AuthorId == userId,
                OwnedIngredientIds = (await OwnedIngredientIdsAsync()).ToHashSet()
            };

            // the author of a private recipe sees the moderator's decision, if there is one
            if (model.IsAuthor && recipe.Visibility == RecipeVisibilities.Private)
            {
                var unpublished = await _context.RecipeReports.AsNoTracking().Where(r => r.RecipeId == id && r.ReportStatus == RecipeReportStatuses.Unpublished).OrderByDescending(r => r.DateReviewed).FirstOrDefaultAsync();

                model.UnpublishNote = unpublished?.ReviewNote;
                model.UnpublishDate = unpublished?.DateReviewed;
            }

            return View(model);
        }

        // ingredient search for the form (JSON); for the ingredientpicker, waits for 2 characters and outputs at most 15 results
        [HttpGet]
        public async Task<IActionResult> SearchIngredients(string? q)
        {
            q = IngredientNormalizer.Normalize(q ?? string.Empty);

            if (q.Length < 2)
            {
                return Json(Array.Empty<object>());
            }

            var items = await _context.Ingredients.AsNoTracking().Where(i => i.IngredientNameNormalized.Contains(q) || EF.Functions.TrigramsSimilarity(i.IngredientNameNormalized, q) >= 0.17)
                .OrderByDescending(i => EF.Functions.TrigramsSimilarity(i.IngredientNameNormalized, q)).Take(15).Select(i => new { id = i.IngredientId, name = i.IngredientName, category = i.Category.CategoryName })
                .ToListAsync();

            return Json(items);
        }

        // units for the dropdowns and the ingredient names of the lines, always read from database
        private async Task FillDisplayAsync(RecipeFormViewModels form)
        {
            form.Units = await _context.Units.AsNoTracking().OrderBy(u => u.UnitName).ToListAsync();

            var ids = form.Lines.Select(l => l.IngredientId).Distinct().ToList();

            var names = await _context.Ingredients.AsNoTracking().Where(i => ids.Contains(i.IngredientId)).ToDictionaryAsync(i => i.IngredientId, i => i.IngredientName);

            foreach (var line in form.Lines)
            {
                line.IngredientName = names.TryGetValue(line.IngredientId, out var name) ? name : "Unknown ingredient";
            }
        }

        private async Task ValidateFormAsync(RecipeFormViewModels form)
        {
            if (form.Visibility != RecipeVisibilities.Private && form.Visibility != RecipeVisibilities.Public)
            {
                ModelState.AddModelError(nameof(form.Visibility), "Choose who can see this recipe.");
            }

            if (form.Lines.Count == 0)
            {
                ModelState.AddModelError("", "Add at least one ingredient.");
            }

            var ids = form.Lines.Select(l => l.IngredientId).Distinct().ToList();

            if (ids.Count != form.Lines.Count)
            {
                ModelState.AddModelError("", "An ingredient appears more than once. Combine the amounts in one line.");
            }

            var names = await _context.Ingredients.AsNoTracking().Where(i => ids.Contains(i.IngredientId)).ToDictionaryAsync(i => i.IngredientId, i => i.IngredientName);

            var unitIds = await _context.Units.AsNoTracking().Select(u => u.UnitId).ToListAsync();

            foreach (var line in form.Lines)
            {
                if (!names.TryGetValue(line.IngredientId, out var name))
                {
                    ModelState.AddModelError("", "A selected ingredient no longer exists.");
                    continue;
                }

                if (line.Quantity.HasValue != line.UnitId.HasValue)
                {
                    ModelState.AddModelError("", $"For {name}, enter both quantity and unit, or leave both empty.");
                }

                // recipe amount are not limited to the 0.25 piece like the inventory and shopping list amounts
                if (line.Quantity.HasValue)
                {
                    if (line.Quantity.Value <= 0)
                    {
                        ModelState.AddModelError("", $"The quantity of {name} must be greater than zero.");
                    }
                    else if (line.Quantity.Value > 99999999.99m || decimal.Round(line.Quantity.Value, 2) != line.Quantity.Value)
                    {
                        ModelState.AddModelError("", $"The quantity of {name} may have at most two decimal places and be no greater than 99,999,999.99.");
                    }
                }

                if (line.UnitId.HasValue && !unitIds.Contains(line.UnitId.Value))
                {
                    ModelState.AddModelError("", $"Choose a valid unit for {name}.");
                }

                if (line.Note != null && line.Note.Length > 100)
                {
                    ModelState.AddModelError("", $"The note for {name} may be at most 100 characters.");
                }
            }
        }

        private static List<RecipeIngredient> ToEntities(IEnumerable<RecipeIngredientLineViewModel> lines)
        {
            return lines.Select(l => new RecipeIngredient
            {
                IngredientId = l.IngredientId,
                UnitId = l.UnitId,
                Quantity = l.Quantity,
                Note = string.IsNullOrWhiteSpace(l.Note) ? null : l.Note.Trim()
            }).ToList();
        }

        // create
        [HttpGet]
        public async Task<IActionResult> Create()
        {
            var form = new RecipeFormViewModels();
            await FillDisplayAsync(form);
            return View("Form", form);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(RecipeFormViewModels form)
        {
            await ValidateFormAsync(form);

            if (!ModelState.IsValid)
            {
                await FillDisplayAsync(form);
                return View("Form", form);
            }

            var now = Now;
            var recipe = new Recipe
            {
                AuthorId = UserId,
                Title = form.Title.Trim(),
                Servings = form.Servings,
                PrepMinutes = form.PrepMinutes,
                CookMinutes = form.CookMinutes,
                Instructions = form.Instructions.Trim(),
                Visibility = form.Visibility,
                DateCreated = now,
                DateUpdated = now,
                Ingredients = ToEntities(form.Lines)
            };

            // the recipe and its lines are saved together
            _context.Recipes.Add(recipe);
            await _context.SaveChangesAsync();

            TempData["RecipeMessage"] = "Recipe saved.";
            return RedirectToAction(nameof(Details), new { id = recipe.RecipeId });
        }

        // edit for the author only
        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            var userId = UserId;

            var recipe = await _context.Recipes.AsNoTracking().Include(r => r.Ingredients).FirstOrDefaultAsync(r => r.RecipeId == id && r.AuthorId == userId);

            if (recipe == null)
            {
                return NotFound();
            }

            var form = new RecipeFormViewModels
            {
                RecipeId = recipe.RecipeId,
                Title = recipe.Title,
                Servings = recipe.Servings,
                PrepMinutes = recipe.PrepMinutes,
                CookMinutes = recipe.CookMinutes,
                Instructions = recipe.Instructions,
                Visibility = recipe.Visibility,
                Lines = recipe.Ingredients.Select(i => new RecipeIngredientLineViewModel
                {
                    IngredientId = i.IngredientId,
                    Quantity = i.Quantity,
                    UnitId = i.UnitId,
                    Note = i.Note
                }).ToList()
            };

            await FillDisplayAsync(form);
            return View("Form", form);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, RecipeFormViewModels form)
        {
            var userId = UserId;

            var recipe = await _context.Recipes.FirstOrDefaultAsync(r => r.RecipeId == id && r.AuthorId == userId);

            if (recipe == null)
            {
                return NotFound();
            }

            form.RecipeId = id;
            await ValidateFormAsync(form);

            if (!ModelState.IsValid)
            {
                await FillDisplayAsync(form);
                return View("Form", form);
            }

            await using var transaction = await _context.Database.BeginTransactionAsync();

            // lines are replaced as a whole, deleting to avoid clashes with the unique rule for recipe and ingredient
            await _context.RecipeIngredients.Where(i => i.RecipeId == id).ExecuteDeleteAsync();

            recipe.Title = form.Title.Trim();
            recipe.Servings = form.Servings;
            recipe.PrepMinutes = form.PrepMinutes;
            recipe.CookMinutes = form.CookMinutes;
            recipe.Instructions = form.Instructions.Trim();
            recipe.Visibility = form.Visibility;
            recipe.DateUpdated = Now;

            var lines = ToEntities(form.Lines);
            foreach (var line in lines)
            {
                line.RecipeId = id;
            }

            _context.RecipeIngredients.AddRange(lines);

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            TempData["RecipeMessage"] = "Recipe updated.";
            return RedirectToAction(nameof(Details), new { id });
        }

        // delete, only available for the author
        [HttpGet]
        public async Task<IActionResult> Delete(int id)
        {
            var userId = UserId;

            var recipe = await _context.Recipes.AsNoTracking().FirstOrDefaultAsync(r => r.RecipeId == id && r.AuthorId == userId);

            if (recipe == null)
            {
                return NotFound();
            }

            return View(recipe);
        }

        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var userId = UserId;

            // the lines are removed by the cascade
            var removed = await _context.Recipes.Where(r => r.RecipeId == id && r.AuthorId == userId).ExecuteDeleteAsync();
            if (removed == 0)
            {
                return NotFound();
            }

            TempData["RecipeMessage"] = "Recipe deleted.";
            return RedirectToAction(nameof(Index));
        }

        // browsing public recipes
        [HttpGet]
        public async Task<IActionResult> Browse(string? search)
        {
            var owned = await OwnedIngredientIdsAsync();

            var query = _context.Recipes.AsNoTracking().Where(r => r.Visibility == RecipeVisibilities.Public);

            if (!string.IsNullOrWhiteSpace(search))
            {
                search = search.Trim().ToLowerInvariant();
                query = query.Where(r => r.Title.ToLower().Contains(search));
            }

            // in order to not load every recipe available, taking 200 in the beginning
            var recipes = await query.OrderByDescending(r => r.DateUpdated).Take(200).Select(r => new RecipeCardViewModel
            {
                RecipeId = r.RecipeId,
                Title = r.Title,
                AuthorName = r.Author.DisplayName,
                Visibility = r.Visibility,
                Servings = r.Servings,
                TotalMinutes = (r.PrepMinutes ?? 0) + (r.CookMinutes ?? 0),
                IngredientCount = r.Ingredients.Count,
                HaveCount = r.Ingredients.Count(i => owned.Contains(i.IngredientId)),
                DateUpdated = r.DateUpdated
            }).ToListAsync();

            // ordered the 200 most recent by the share of ingredients the household has
            recipes = recipes.OrderByDescending(r => (double)r.HaveCount / Math.Max(1, r.IngredientCount)).ThenByDescending(r => r.DateUpdated).ToList();

            ViewData["Search"] = search;
            return View(recipes);
        }

        // adding the missing ingredients of a recipe to the shopping list
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddMissingToShoppingList(int id)
        {
            var userId = UserId;

            var recipe = await _context.Recipes.AsNoTracking().Include(r => r.Ingredients).ThenInclude(r => r.Ingredient).Include(r => r.Ingredients).ThenInclude(r => r.Unit).FirstOrDefaultAsync(r => r.RecipeId == id && (r.AuthorId == userId || r.Visibility == RecipeVisibilities.Public));

            if (recipe == null)
            {
                return NotFound();
            }

            var owned = await OwnedIngredientIdsAsync();

            // the shopping list holds only one entry per ingredient
            var listed = (await _context.ShoppingListItems.Include(i => i.Unit).Where(i => i.HouseholdId == HouseholdId && !i.IsPurchased).ToListAsync()).GroupBy(i => i.IngredientId).ToDictionary(g => g.Key, g => g.First());

            var dateAdded = Now;

            var added = 0;
            var filled = 0;
            var differences = new List<string>();

            foreach (var line in recipe.Ingredients.Where(i => !owned.Contains(i.IngredientId)))
            {
                if (!listed.TryGetValue(line.IngredientId, out var existing))
                {
                    // if not on the list
                    _context.ShoppingListItems.Add(new ShoppingListItem
                    {
                        HouseholdId = HouseholdId,
                        IngredientId = line.IngredientId,
                        Quantity = line.Quantity,
                        UnitId = line.UnitId,
                        IsPurchased = false,
                        ItemSource = "recipe",
                        DateAdded = dateAdded
                    });
                    added++;
                }
                else if (!existing.Quantity.HasValue && line.Quantity.HasValue)
                {
                    // listed without amount, updating to recipe amount
                    existing.Quantity = line.Quantity;
                    existing.UnitId = line.UnitId;
                    filled++;
                }
                else if (line.Quantity.HasValue && (existing.Quantity != line.Quantity || existing.UnitId != line.UnitId))
                {
                    // if a different amount is already listed, the user decides
                    differences.Add($"{line.Ingredient.IngredientName} (wanted {Amount(line.Quantity, line.Unit)}, list has {Amount(existing.Quantity, existing.Unit)})");
                }
            }

            await _context.SaveChangesAsync();

            var parts = new List<string>();

            if (added > 0) parts.Add($"{added} missing {(added == 1 ? "ingredient was" : "ingredients were")} added to your shopping list.");
            if (filled > 0) parts.Add($"{filled} {(filled == 1 ? "item" : "items")} already on the list now {(filled == 1 ? "has" : "have")} the recipe amount.");
            if (differences.Count > 0) parts.Add("Already on your list with a different amount: " + string.Join("; ", differences) + ". Edit them on the shopping list if needed.");


            TempData["RecipeMessage"] = parts.Count > 0 ? string.Join(" ", parts) : "Nothing to add: you have everything, or it's already on your shopping list.";

            return RedirectToAction(nameof(Details), new { id });
        }
    }
}
