namespace WorkFlow.Mvc.Models;

public enum ProjectRole { Owner, Admin, Member, Viewer }

public class ProjectMember
{
    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    public string UserId { get; set; } = string.Empty;
    public ProjectRole Role { get; set; } = ProjectRole.Member;
}
