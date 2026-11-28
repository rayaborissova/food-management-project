using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace FoodManagementProject.Models
{
    // the form for recipe reporting
    public class RecipeReportFormViewModel
    {
        public int RecipeId { get; set; }
        [Required]
        [Display(Name = "What is wrong?")]
        public string Reason { get; set; } = string.Empty;
        [StringLength(300)]
        public string? Note { get; set; }
        [ValidateNever]
        public string RecipeTitle { get; set; } = string.Empty;
        [ValidateNever]
        public string AuthorName { get; set; } = string.Empty;
    }

    // the moderator's decision page
    public class RecipeReportDecisionViewModel
    {
        public int ReportId { get; set; }
        public string? Note { get; set; }
        [ValidateNever]
        public RecipeReport Report { get; set; } = null!;

        // other reports about the same recipe
        [ValidateNever]
        public int OtherOpenReports { get; set; }
    }
}
