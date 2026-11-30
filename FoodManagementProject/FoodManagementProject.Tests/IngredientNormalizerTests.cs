using System;
using System.Collections.Generic;
using System.Text;
using FoodManagementProject.Services;
using Microsoft.CodeAnalysis.Host.Mef;

namespace FoodManagementProject.Tests
{
    public class IngredientNormalizerTests
    {
        [Fact]
        public void Normalize_NameWitchCapitals_ReturnsLowercase()
        {
            var result = IngredientNormalizer.Normalize("Chicken Breast");
            Assert.Equal("chicken breast", result);
        }

        [Fact]
        public void NormalizeRemoveExtraSpaces()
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
            var result = IngredientNormalizer.Normalize("Chicken Breast");
            Assert.Equal("chicken breast", result);
        }


    }

}
