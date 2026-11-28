namespace FoodManagementProject.Models
{
    public class RecipeReportStatuses
    {
        public const string Open = "open";
        public const string Dismissed = "dismissed";
        public const string Unpublished = "unpublished";
    }

    public static class RecipeReportReasons
    {
        public const string Inappropriate = "inappropriate";
        public const string Misleading = "misleading";
        public const string Spam = "spam";
        public const string Other = "other";

        public static readonly (string Value, string Label)[] All =
        {
            (Inappropriate, "Inappropriate or offensive"),
            (Misleading, "Misleading or unsafe instructions"),
            (Spam, "Spam"),
            (Other, "Something else")
        };

        public static string Label(string value)
        {
            return All.FirstOrDefault(r => r.Value == value).Label ?? value;
        }
    }

    public class RecipeReport
    {
        public int ReportId { get; set; }
        public int RecipeId { get; set; }
        public int ReportedBy { get; set; }
        public string Reason { get; set; } = null!;
        public string? Note { get; set; }
        public string ReportStatus { get; set; } = RecipeReportStatuses.Open;
        public DateTime DateCreated { get; set; }
        public int? ReviewedBy { get; set; }
        public DateTime? DateReviewed { get; set; }
        public string? ReviewNote { get; set; }

        public Recipe Recipe { get; set; } = null!;
        public AppUser Reporter { get; set; } = null!;
        public AppUser? Reviewer { get; set; }

    }

}

