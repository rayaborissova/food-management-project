using FoodManagementProject.Services;

namespace FoodManagementProject.Tests
{
    public class IngredientNormalizerTests
    {
        [Fact]
        public void Normalize_NameWithCapitals_ReturnsLowercase()
        {
            var result = IngredientNormalizer.Normalize("Chicken Breast");
            Assert.Equal("chicken breast", result);
        }

        [Fact]
        public void Normalize_ExtraSpaces_CollapsesToOne()
        {
            var result = IngredientNormalizer.Normalize("   chicken     breast");
            Assert.Equal("chicken breast", result);
        }

        [Fact]
        public void Normalize_TreatsTabsAsSpaces()
        {
            var result = IngredientNormalizer.Normalize("rice\tflour");
            Assert.Equal("rice flour", result);
        }

        [Fact]
        public void Clean_ExtraSpaces_KeepsCapitals()
        {
            var result = IngredientNormalizer.Clean("    Olive    Oil ");
            Assert.Equal("Olive Oil", result);
        }

        [Fact]
        public void Normalize_EmptyString_ReturnsEmpty()
        {
            var result = IngredientNormalizer.Normalize("");
            Assert.Equal("", result);
        }

        [Fact]
        public void Normalize_SameNameDifferentCase_AreEqual ()
        {
            var first = IngredientNormalizer.Normalize("CHICKEN BREAST");
            var second = IngredientNormalizer.Normalize("Chicken Breast");
            Assert.Equal(first, second);
        }
    }

}
