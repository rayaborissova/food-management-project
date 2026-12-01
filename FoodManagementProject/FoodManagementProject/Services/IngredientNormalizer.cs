namespace FoodManagementProject.Services
{
    // the search and duplicate checking and the stored ingredient_name_normalized must use the same rule or search would stop finding ingredients
    public static class IngredientNormalizer
    {
        // trims and collapses repeated spaces, the name as it is displayed and stored
        public static string Clean(string name)
        {
            return string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)); // null separator splits on any white space
        }

        // lowercase cleaned variant stored in ingredient_name_normalized and used for the search and duplicate checks
        public static string Normalize(string name)
        {
            return Clean(name).ToLowerInvariant();
        }
    }
}
