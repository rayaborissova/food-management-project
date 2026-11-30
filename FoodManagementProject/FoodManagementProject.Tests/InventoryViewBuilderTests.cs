using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text;
using FoodManagementProject.Models;
using FoodManagementProject.Services;


namespace FoodManagementProject.Tests
{
    public class InventoryViewBuilderTests
    {
        private static readonly DateOnly Today = new DateOnly(2026, 12, 1);
        private static readonly Unit Grams = new Unit { UnitId = 1, UnitName = "gram", Abbreviation = "g" };

        private static InventoryBatch Batch(int batchId, int ingredientId, string name, decimal? quantity = null, Unit? unit = null, int? daysUntilExpiry = null)
        {
            return new InventoryBatch
            {
                IngredientBatchId = batchId,
                IngredientId = ingredientId,
                Ingredient = new Ingredient { IngredientId = ingredientId, IngredientName = name, CategoryId = 1, Category = new Category { CategoryId = 1, CategoryName = "Dairy" } },
                Quantity = quantity,
                Unit = unit,
                UnitId = unit?.UnitId,
                ExpirationDate = daysUntilExpiry.HasValue ? Today.AddDays(daysUntilExpiry.Value) : null
            };
        }

        [Fact]
        public void Build_SameIngredient_IsGroupedIntoOneRow()
        {
            var batches = new List<InventoryBatch> { Batch(1, 1, "Milk"), Batch(2, 1, "Milk") };

            var result = InventoryViewBuilder.Build(batches, Today);

            var group = Assert.Single(result.Groups);
            Assert.Equal(2, group.Batches.Count());
        }

        [Fact]
        public void Build_PastDate_IsExpired()
        {
            var batches = new List<InventoryBatch> { Batch(1, 1, "Milk", daysUntilExpiry: -1)};

            var result = InventoryViewBuilder.Build(batches, Today);

            Assert.Equal("expired", result.Groups.First().Status);
            Assert.Equal(1, result.ExpireCount);
        }

        [Fact]
        public void Build_DifferentIngredients_AreSeparateRows()
        {
            var batches = new List<InventoryBatch> { Batch(1, 1, "Milk"), Batch(2, 2, "Butter") };

            var result = InventoryViewBuilder.Build(batches, Today);

            Assert.Equal(2, result.Groups.Count());
        }

        [Fact]
        public void Build_WithinThreeDays_IsSoon()
        {
            var batches = new List<InventoryBatch> { Batch(1, 1, "Milk", daysUntilExpiry: 3) };

            var result = InventoryViewBuilder.Build(batches, Today);

            Assert.Equal("soon", result.Groups.First().Status);
        }

        [Fact]
        public void Build_AfterThreeDays_IsOk()
        {
            var batches = new List<InventoryBatch> { Batch(1, 1, "Milk", daysUntilExpiry: 4) };

            var result = InventoryViewBuilder.Build(batches, Today);

            Assert.Equal("ok", result.Groups.First().Status);
        }

        [Fact]
        public void Build_NoDate_ShowsNoDate()
        {
            var batches = new List<InventoryBatch> { Batch(1, 1, "Milk") };

            var result = InventoryViewBuilder.Build(batches, Today);

            Assert.Equal("none", result.Groups.First().Status);
            Assert.Equal("No date", result.Groups.First().ExpiryText);
        }

        [Fact]
        public void Build_GroupTakesWorstStatus()
        {
            var batches = new List<InventoryBatch> { Batch(1, 1, "Milk", daysUntilExpiry: -1), Batch(2, 1, "Milk", daysUntilExpiry: 10) };

            var result = InventoryViewBuilder.Build(batches, Today);

            Assert.Equal("expired", result.Groups.First().Status);
        }

        [Fact]
        public void Build_SameUnit_AmountsAreSummed()
        {
            var batches = new List<InventoryBatch> { Batch(1, 1, "Flour", 200, Grams), Batch(2, 1, "Flour", 300, Grams) };

            var result = InventoryViewBuilder.Build(batches, Today);

            Assert.Equal("Dairy · 2 batches · 500 g total", result.Groups.First().MetaText);
        }

        [Fact]
        public void Build_SoonestExpiryComesFirst()
        {
            var batches = new List<InventoryBatch> { Batch(1, 1, "Milk", daysUntilExpiry: 10), Batch(2, 2, "Yogurt", daysUntilExpiry: 1) };

            var result = InventoryViewBuilder.Build(batches, Today);

            Assert.Equal("Yogurt", result.Groups.First().IngredientName);
        }

    }
}
