using System.ComponentModel.DataAnnotations;

namespace TaskFlow.Models
{
    // A saved set of tasks ("New client onboarding"): a task and everything under it, created again in one click.
    public class TaskTemplate
    {
        public int Id { get; set; }
        public int CompanyId { get; set; }

        [Required, MaxLength(100)]
        public string Name { get; set; } = "";

        // JSON list of TemplateItem, parents before their children.
        public string Items { get; set; } = "[]";

        public DateTime CreatedDate { get; set; }

        public List<TemplateItem> ItemList() => System.Text.Json.JsonSerializer.Deserialize<List<TemplateItem>>(Items) ?? new();
    }

    // One task of a template. Parent = index of its parent in the list, or -1 for the top.
    public record TemplateItem(string Title, string? Description, TaskFlow.Helpers.WorkItemType Type, string? Labels, string? Checklist,
        decimal? EstimatedHours, int? StoryPoints, int Parent);
}
