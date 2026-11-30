using WorkFlow.Mvc.Models;

namespace WorkFlow.Mvc.ViewModels;

public sealed class ProjectIndexViewModel
{
    public required IReadOnlyList<Project> Projects { get; init; }
}
