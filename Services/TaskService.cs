using Microsoft.EntityFrameworkCore;
using WorkFlow.Mvc.Data;
using WorkFlow.Mvc.Enums;
using WorkFlow.Mvc.Exceptions;
using WorkFlow.Mvc.Interfaces;
using WorkFlow.Mvc.Models;

namespace WorkFlow.Mvc.Services;

public class TaskService : ITaskService
{
    private readonly WorkFlowDbContext _dbContext;
    private readonly ICurrentUser? _currentUser;

    public TaskService(WorkFlowDbContext dbContext, ICurrentUser? currentUser = null)
    {
        _dbContext = dbContext;
        _currentUser = currentUser;
    }

    private IQueryable<TaskItem> OwnedTasks(bool tracking = false, Guid? projectId = null, bool includeArchived = false)
    {
        var userId = _currentUser?.UserId;
        var query = tracking ? _dbContext.Tasks : _dbContext.Tasks.AsNoTracking();
        return query.Include(task => task.Project).Where(task => userId != null && task.OwnerId == userId &&
            task.Project != null && task.Project.OwnerId == userId &&
            (projectId.HasValue ? task.ProjectId == projectId.Value : includeArchived || !task.Project.IsArchived));
    }

    public void GorevEkle(TaskItem yeniGorev, Guid? projectId = null)
    {
        AlanlariDogrula(yeniGorev.Title, yeniGorev.Description, yeniGorev.Priority, yeniGorev.Status, yeniGorev.DueDate);
        var userId = _currentUser?.UserId;
        if (string.IsNullOrWhiteSpace(userId)) throw new UnauthorizedAccessException("Oturum açmanız gerekiyor.");
        var projectService = new ProjectService(_dbContext, _currentUser!);
        var project = projectId.HasValue ? projectService.GetProject(projectId.Value) : projectService.GetOrCreateDefault();
        if (project is null) throw new GecersizGorevException("Proje bulunamadı.");
        using var transaction = _dbContext.Database.BeginTransaction();
        project = LockProject(project.Id);
        yeniGorev.AssignOwner(userId);
        yeniGorev.ProjectId = project.Id;
        yeniGorev.Project = project;
        yeniGorev.TaskCodePrefix = project.TaskCodePrefix;
        if (!project.IsDefault)
        {
            yeniGorev.AssignProjectCode(project.NextTaskNumber, project.TaskCodePrefix);
            project.NextTaskNumber = checked(project.NextTaskNumber + 1);
        }
        yeniGorev.Title = yeniGorev.Title.Trim();
        yeniGorev.Description = yeniGorev.Description?.Trim() ?? string.Empty;
        _dbContext.Tasks.Add(yeniGorev);
        _dbContext.SaveChanges();
        transaction.Commit();
    }

    private Project LockProject(Guid projectId)
    {
        var userId = _currentUser?.UserId;
        var project = _dbContext.Projects.FromSqlInterpolated($"SELECT * FROM \"Projects\" WHERE \"Id\"={projectId} AND \"OwnerId\"={userId} FOR UPDATE")
            .AsEnumerable().SingleOrDefault();
        if (project is null) throw new GecersizGorevException("Proje bulunamadı.");
        _dbContext.Entry(project).Reload();
        if (project.IsArchived) throw new GecersizGorevException("Görev değiştirmek için projeyi arşivden çıkarın veya aktif bir proje seçin.");
        return project;
    }

    private static void AlanlariDogrula(string title, string? description, Priority priority, Status status, DateTime? dueDate)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new GecersizGorevException("Görev başlığı boş olamaz!");
        }

        if (title.Length > 120 || description?.Length > 1000 ||
            !Enum.IsDefined(priority) || !Enum.IsDefined(status))
            throw new GecersizGorevException("Görev alanlarını kontrol edin.");
        if (dueDate.HasValue && dueDate.Value.Kind != DateTimeKind.Utc)
            throw new GecersizGorevException("Son teslim tarihi UTC olmalıdır.");

        if (dueDate.HasValue && TaskDates.LocalDate(dueDate.Value).Year is < 1900 or > 9998)
            throw new GecersizGorevException("1900 ile 9998 yılları arasında bir tarih seçin.");
    }

    public TaskItem? GorevGetir(Guid id) => OwnedTasks(includeArchived: true).SingleOrDefault(task => task.Id == id);

    public bool GorevGuncelle(Guid id, string title, string? description, Priority priority, Status status, DateTime? dueDate)
    {
        AlanlariDogrula(title, description, priority, status, dueDate);
        using var transaction = _dbContext.Database.BeginTransaction();
        var task = OwnedTasks(true, includeArchived: true).SingleOrDefault(task => task.Id == id);
        if (task is null) return false;
        LockProject(task.ProjectId);
        _dbContext.Entry(task).Reload();
        if (_dbContext.Entry(task).State == EntityState.Detached) return false;
        task.Title = title.Trim();
        task.Description = description?.Trim() ?? string.Empty;
        task.Priority = priority;
        task.Status = status;
        task.DueDate = dueDate;
        try { _dbContext.SaveChanges(); transaction.Commit(); }
        catch (DbUpdateConcurrencyException) { return false; }
        return true;
    }

    public TaskPage SayfaliGorevleriGetir(string? search = null, Status? status = null, Priority? priority = null,
        TaskSort sort = TaskSort.Newest, int page = 1, int pageSize = 10, Guid? projectId = null)
    {
        if (page < 1 || pageSize is < 5 or > 50 || !Enum.IsDefined(sort) ||
            (status.HasValue && !Enum.IsDefined(status.Value)) || (priority.HasValue && !Enum.IsDefined(priority.Value)))
            throw new GecersizGorevException("Listeleme seçeneklerini kontrol edin.");
        var query = ListeSorgusu(search, status, priority, projectId);
        var count = query.Count();
        page = Math.Min(page, Math.Max(1, (int)Math.Ceiling(count / (double)pageSize)));
        IOrderedQueryable<TaskItem> ordered = sort switch
        {
            TaskSort.Oldest => query.OrderBy(t => t.CreatedDate).ThenBy(t => t.Id),
            TaskSort.PriorityHigh => query.OrderByDescending(t => t.Priority == Priority.Critical ? 3 : t.Priority == Priority.High ? 2 : t.Priority == Priority.Normal ? 1 : 0).ThenByDescending(t => t.CreatedDate).ThenBy(t => t.Id),
            TaskSort.PriorityLow => query.OrderBy(t => t.Priority == Priority.Critical ? 3 : t.Priority == Priority.High ? 2 : t.Priority == Priority.Normal ? 1 : 0).ThenByDescending(t => t.CreatedDate).ThenBy(t => t.Id),
            TaskSort.DueSoon => query.OrderBy(t => t.DueDate == null).ThenBy(t => t.DueDate).ThenByDescending(t => t.CreatedDate).ThenBy(t => t.Id),
            TaskSort.DueLatest => query.OrderBy(t => t.DueDate == null).ThenByDescending(t => t.DueDate).ThenByDescending(t => t.CreatedDate).ThenBy(t => t.Id),
            _ => query.OrderByDescending(t => t.CreatedDate).ThenBy(t => t.Id)
        };
        return new TaskPage { Items = ordered.Skip((page - 1) * pageSize).Take(pageSize).ToList(),
            TotalCount = count, Page = page, PageSize = pageSize };
    }

    public void GorevSil(Guid gorevId)
    {
        using var transaction = _dbContext.Database.BeginTransaction();
        TaskItem? gorev = OwnedTasks(true, includeArchived: true).SingleOrDefault(task => task.Id == gorevId);
        if (gorev is null)
        {
            throw new GecersizGorevException("Silinecek görev bulunamadı.");
        }

        LockProject(gorev.ProjectId);
        _dbContext.Entry(gorev).Reload();
        if (_dbContext.Entry(gorev).State == EntityState.Detached)
            throw new GecersizGorevException("Silinecek görev bulunamadı.");
        _dbContext.Tasks.Remove(gorev);
        _dbContext.SaveChanges();
        transaction.Commit();
    }

    public void GorevDurumunuGuncelle(Guid gorevId, Status yeniDurum)
    {
        if (!Enum.IsDefined(yeniDurum))
        {
            throw new GecersizGorevException("Geçersiz görev durumu.");
        }

        using var transaction = _dbContext.Database.BeginTransaction();
        TaskItem? gorev = OwnedTasks(true, includeArchived: true).SingleOrDefault(task => task.Id == gorevId);
        if (gorev is null)
        {
            throw new GecersizGorevException("Güncellenecek görev bulunamadı.");
        }

        LockProject(gorev.ProjectId);
        _dbContext.Entry(gorev).Reload();
        if (_dbContext.Entry(gorev).State == EntityState.Detached)
            throw new GecersizGorevException("Güncellenecek görev bulunamadı.");
        gorev.Status = yeniDurum;
        _dbContext.SaveChanges();
        transaction.Commit();
    }

    public List<TaskItem> TumGorevleriGetir(string? search = null, Status? status = null, Priority? priority = null, Guid? projectId = null)
    {
        return ListeSorgusu(search, status, priority, projectId).ToList();
    }

    public IQueryable<TaskItem> ListeSorgusu(string? search = null, Status? status = null, Priority? priority = null, Guid? projectId = null)
    {
        var query = OwnedTasks(projectId: projectId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            var codeNumber = 0L;
            var separator = term.LastIndexOf('-');
            var codePrefix = separator > 0 ? term[..separator].ToUpperInvariant() : string.Empty;
            var isCodeSearch = separator > 0 &&
                long.TryParse(term.AsSpan(separator + 1), System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out codeNumber) && codeNumber > 0;
            var pattern = "%" + term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            query = query.Where(task => EF.Functions.ILike(task.Title, pattern, "\\") ||
                EF.Functions.ILike(task.Description, pattern, "\\") ||
                (isCodeSearch && task.CodeNumber == codeNumber && task.TaskCodePrefix == codePrefix));
        }
        if (status.HasValue) query = query.Where(task => task.Status == status.Value);
        if (priority.HasValue) query = query.Where(task => task.Priority == priority.Value);
        return query.OrderByDescending(gorev => gorev.CreatedDate)
            .ThenBy(gorev => gorev.Id);
    }

    public List<TaskItem> TakvimGorevleriniGetir(DateTime startUtc, DateTime endUtc,
        string? search = null, Status? status = null, Priority? priority = null, Guid? projectId = null)
    {
        TakvimFiltreleriniDogrula(search, status, priority);
        if (startUtc.Kind != DateTimeKind.Utc || endUtc.Kind != DateTimeKind.Utc || startUtc >= endUtc)
            throw new GecersizGorevException("Geçerli bir UTC tarih aralığı seçin.");

        return ListeSorgusu(search, status, priority, projectId)
            .Where(task => task.DueDate.HasValue && task.DueDate.Value >= startUtc && task.DueDate.Value < endUtc)
            .OrderBy(task => task.DueDate).ThenBy(task => task.CreatedDate).ThenBy(task => task.Id)
            .ToList();
    }

    public TaskPage TarihsizGorevleriGetir(string? search = null, Status? status = null, Priority? priority = null,
        int page = 1, int pageSize = 10, Guid? projectId = null)
    {
        TakvimFiltreleriniDogrula(search, status, priority);
        if (page < 1 || pageSize is < 5 or > 50)
            throw new GecersizGorevException("Tarihsiz görev sayfalama seçeneklerini kontrol edin.");

        var query = ListeSorgusu(search, status, priority, projectId).Where(task => task.DueDate == null);
        var count = query.Count();
        page = Math.Min(page, Math.Max(1, (int)Math.Ceiling(count / (double)pageSize)));
        return new TaskPage
        {
            Items = query.Skip((page - 1) * pageSize).Take(pageSize).ToList(),
            TotalCount = count, Page = page, PageSize = pageSize
        };
    }

    private static void TakvimFiltreleriniDogrula(string? search, Status? status, Priority? priority)
    {
        if (search?.Length > 200 || (status.HasValue && !Enum.IsDefined(status.Value)) ||
            (priority.HasValue && !Enum.IsDefined(priority.Value)))
            throw new GecersizGorevException("Takvim filtrelerini kontrol edin.");
    }

    public TaskSummary OzetGetir(Guid? projectId = null) => OwnedTasks(projectId: projectId).GroupBy(task => 1)
        .Select(group => new TaskSummary
        {
            Total = group.Count(),
            Todo = group.Count(task => task.Status == Status.Todo),
            InProgress = group.Count(task => task.Status == Status.InProgress),
            Completed = group.Count(task => task.Status == Status.Completed)
        }).SingleOrDefault() ?? new TaskSummary();
}
