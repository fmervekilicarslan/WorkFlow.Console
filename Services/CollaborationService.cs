using Microsoft.EntityFrameworkCore;
using WorkFlow.Mvc.Data;
using WorkFlow.Mvc.Exceptions;
using WorkFlow.Mvc.Interfaces;
using WorkFlow.Mvc.Models;
using WorkFlow.Mvc.ViewModels;

namespace WorkFlow.Mvc.Services;

public sealed class CollaborationService(WorkFlowDbContext db, ICurrentUser currentUser) : ICollaborationService
{
    private readonly ProjectAuthorization authorization = new(db, currentUser);

    public IReadOnlyList<ProjectUserViewModel> GetDefaultMembers()
    {
        var projectId = db.Projects.Where(project => project.IsDefault && project.OwnerId == currentUser.UserId)
            .Select(project => (Guid?)project.Id).SingleOrDefault();
        if (projectId.HasValue) return GetMembers(projectId.Value);
        return db.Users.AsNoTracking().Where(user => currentUser.UserId != null && user.Id == currentUser.UserId)
            .Select(user => new ProjectUserViewModel(user.Id, user.DisplayName ?? user.UserName ?? "Kullanıcı", "", user.PhotoKey, ProjectRole.Owner)).ToList();
    }

    public IReadOnlyList<ProjectUserViewModel> GetMembers(Guid projectId)
    {
        if (!authorization.AccessibleProjects().Any(project => project.Id == projectId)) return [];
        var project = authorization.AccessibleProjects().AsNoTracking().Single(item => item.Id == projectId);
        var mayManage = authorization.Permissions(project).CanManageMembers;
        return db.ProjectMembers.AsNoTracking().Where(member => member.ProjectId == projectId)
            .OrderBy(member => member.Role).ThenBy(member => member.User.DisplayName ?? member.User.UserName)
            .Select(member => new ProjectUserViewModel(member.UserId,
                member.User.DisplayName ?? member.User.UserName ?? "Kullanıcı", mayManage ? member.User.Email ?? "" : "",
                member.User.PhotoKey, member.Role)).ToList();
    }

    public List<ProjectInvitation> GetInvitations(Guid projectId)
    {
        var project = authorization.AccessibleProjects().AsNoTracking().SingleOrDefault(project => project.Id == projectId);
        if (project is null || !authorization.Permissions(project).CanManageMembers) return [];
        return db.ProjectInvitations.AsNoTracking().Include(item => item.Invitee).Include(item => item.Project)
            .Where(item => item.ProjectId == projectId).OrderByDescending(item => item.CreatedAtUtc).ToList();
    }

    public List<ProjectInvitation> GetMyInvitations()
    {
        var accessibleIds = authorization.AccessibleProjects().Select(project => project.Id).ToHashSet();
        var invitations = db.ProjectInvitations.AsNoTracking().Include(item => item.Project)
            .Where(item => currentUser.UserId != null && item.InviteeId == currentUser.UserId)
            .OrderBy(item => item.Status).ThenByDescending(item => item.CreatedAtUtc).ToList();
        foreach (var invitation in invitations)
        {
            invitation.CanViewProject = invitation.Status == InvitationStatus.Pending || accessibleIds.Contains(invitation.ProjectId);
            invitation.CanRespond = invitation.Status == InvitationStatus.Pending && !invitation.Project.IsArchived;
            if (!invitation.CanViewProject)
                invitation.Project = new Project { Id = invitation.ProjectId, Name = "Özel proje" };
        }
        return invitations;
    }

    public ProjectInvitation Invite(Guid projectId, string email, ProjectRole role)
    {
        using var transaction = db.Database.BeginTransaction();
        var project = Manage(projectId);
        ValidateManagedRole(project, role);
        email = email?.Trim() ?? string.Empty;
        if (email.Length > 256 || !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email))
            throw new GecersizGorevException("Geçerli bir e-posta adresi girin.");
        var normalized = email.Normalize().ToUpperInvariant();
        var invitee = db.Users.SingleOrDefault(user => user.NormalizedEmail == normalized);
        if (invitee is null) throw new GecersizGorevException("Bu e-posta adresiyle kayıtlı bir kullanıcı bulunamadı.");
        if (invitee.Id == project.OwnerId || db.ProjectMembers.Any(member => member.ProjectId == projectId && member.UserId == invitee.Id))
            throw new GecersizGorevException("Bu kullanıcı zaten proje üyesi.");
        if (db.ProjectInvitations.Any(item => item.ProjectId == projectId && item.InviteeId == invitee.Id && item.Status == InvitationStatus.Pending))
            throw new GecersizGorevException("Bu kullanıcı için bekleyen bir davet var.");
        var invitation = new ProjectInvitation { ProjectId = projectId, InviteeId = invitee.Id,
            InvitedById = currentUser.UserId!, Role = role };
        db.ProjectInvitations.Add(invitation);
        db.SaveChanges();
        transaction.Commit();
        return invitation;
    }

    public bool Respond(Guid invitationId, bool accept)
    {
        var identity = db.ProjectInvitations.AsNoTracking().Where(item => item.Id == invitationId && item.InviteeId == currentUser.UserId)
            .Select(item => new { item.ProjectId }).SingleOrDefault();
        if (identity is null) return false;
        using var transaction = db.Database.BeginTransaction();
        var project = db.Projects.FromSqlInterpolated($"SELECT * FROM \"Projects\" WHERE \"Id\"={identity.ProjectId} FOR UPDATE")
            .AsEnumerable().SingleOrDefault();
        if (project is null || project.OwnerId is null) return false;
        db.Entry(project).Reload();
        if (project.IsArchived) return false;
        var invitation = db.ProjectInvitations.SingleOrDefault(item => item.Id == invitationId && item.InviteeId == currentUser.UserId);
        if (invitation is null) return false;
        db.Entry(invitation).Reload();
        if (invitation.Status != InvitationStatus.Pending) return false;
        if (accept)
        {
            if (db.ProjectMembers.Any(member => member.ProjectId == project.Id && member.UserId == currentUser.UserId)) return false;
            db.ProjectMembers.Add(new ProjectMember { ProjectId = project.Id, UserId = invitation.InviteeId, Role = invitation.Role });
        }
        invitation.Status = accept ? InvitationStatus.Accepted : InvitationStatus.Rejected;
        invitation.RespondedAtUtc = DateTime.UtcNow;
        db.SaveChanges();
        transaction.Commit();
        return true;
    }

    public bool Cancel(Guid projectId, Guid invitationId)
    {
        using var transaction = db.Database.BeginTransaction();
        var project = Manage(projectId);
        var invitation = db.ProjectInvitations.SingleOrDefault(item => item.Id == invitationId && item.ProjectId == projectId);
        if (invitation is null) return false;
        db.Entry(invitation).Reload();
        if (invitation.Status != InvitationStatus.Pending) return false;
        ValidateManagedRole(project, invitation.Role);
        invitation.Status = InvitationStatus.Cancelled;
        invitation.RespondedAtUtc = DateTime.UtcNow;
        db.SaveChanges();
        transaction.Commit();
        return true;
    }

    public bool ChangeRole(Guid projectId, string userId, ProjectRole role)
    {
        using var transaction = db.Database.BeginTransaction();
        var project = Manage(projectId);
        ValidateManagedRole(project, role);
        var member = MutableMember(project, userId);
        if (member is null) return false;
        member.Role = role;
        db.SaveChanges();
        transaction.Commit();
        return true;
    }

    public bool RemoveMember(Guid projectId, string userId)
    {
        using var transaction = db.Database.BeginTransaction();
        var project = Manage(projectId);
        var member = MutableMember(project, userId);
        if (member is null) return false;
        db.Tasks.Where(task => task.ProjectId == projectId && task.AssigneeId == userId)
            .ExecuteUpdate(setters => setters.SetProperty(task => task.AssigneeId, (string?)null));
        db.ProjectMembers.Remove(member);
        db.SaveChanges();
        transaction.Commit();
        return true;
    }

    private Project Manage(Guid projectId)
    {
        var project = authorization.Lock(projectId);
        if (project is null || !project.Permissions.CanManageMembers)
            throw new GecersizGorevException("Proje veya işlem yetkisi bulunamadı.");
        return project;
    }

    private static void ValidateManagedRole(Project project, ProjectRole role)
    {
        if (!Enum.IsDefined(role) || role == ProjectRole.Owner ||
            (project.Permissions.Role != ProjectRole.Owner && role == ProjectRole.Admin))
            throw new GecersizGorevException("Bu rol için işlem yetkiniz bulunmuyor.");
    }

    private ProjectMember? MutableMember(Project project, string userId)
    {
        if (userId == project.OwnerId) throw new GecersizGorevException("Proje sahibinin üyeliği ve rolü değiştirilemez.");
        var member = db.ProjectMembers.SingleOrDefault(item => item.ProjectId == project.Id && item.UserId == userId);
        if (member is null) return null;
        db.Entry(member).Reload();
        ValidateManagedRole(project, member.Role);
        return member;
    }
}
