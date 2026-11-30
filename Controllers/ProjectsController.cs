using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WorkFlow.Mvc.Exceptions;
using WorkFlow.Mvc.Interfaces;
using WorkFlow.Mvc.ViewModels;

namespace WorkFlow.Mvc.Controllers;

[Authorize]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class ProjectsController(IProjectService projects, ITaskService tasks) : Controller
{
    [HttpGet]
    public IActionResult Index() => View(new ProjectIndexViewModel { Projects = projects.GetProjects() });

    [HttpGet]
    public IActionResult Details(Guid id)
    {
        var project = projects.GetProject(id);
        if (project is null) return NotFound();
        ViewData["SelectedProject"] = project;
        return View(new ProjectDetailsViewModel { Project = project, Summary = tasks.OzetGetir(id) });
    }

    [HttpGet]
    public IActionResult Create() => View(new ProjectFormViewModel());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Create(ProjectFormViewModel model)
    {
        if (!ModelState.IsValid) return View(model);
        try
        {
            var project = projects.Create(model.Name, model.Description, model.Code, model.Color, model.Icon);
            TempData["Success"] = "Proje oluşturuldu.";
            return RedirectToAction(nameof(Details), new { id = project.Id });
        }
        catch (GecersizGorevException ex) { ModelState.AddModelError(string.Empty, ex.Message); }
        catch (DbUpdateException) { ModelState.AddModelError(string.Empty, "Proje kaydedilemedi. Lütfen tekrar deneyin."); }
        return View(model);
    }

    [HttpGet]
    public IActionResult Edit(Guid id)
    {
        var project = projects.GetProject(id);
        if (project is null) return NotFound();
        ViewData["SelectedProject"] = project;
        return View(new ProjectFormViewModel
        {
            Id = id, Name = project.Name, Description = project.Description, Code = project.Code,
            Color = project.Color, Icon = project.Icon, TaskCodePrefix = project.TaskCodePrefix
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Edit(Guid id, ProjectFormViewModel model)
    {
        var project = projects.GetProject(id);
        if (project is null) return NotFound();
        ViewData["SelectedProject"] = project;
        model.Id = id;
        model.TaskCodePrefix = project.TaskCodePrefix;
        if (!ModelState.IsValid) return View(model);
        try
        {
            if (!projects.Update(id, model.Name, model.Description, model.Code, model.Color, model.Icon)) return NotFound();
            TempData["Success"] = "Proje güncellendi.";
            return RedirectToAction(nameof(Details), new { id });
        }
        catch (GecersizGorevException ex) { ModelState.AddModelError(string.Empty, ex.Message); }
        catch (DbUpdateException) { ModelState.AddModelError(string.Empty, "Proje kaydedilemedi. Lütfen tekrar deneyin."); }
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Archive(Guid id) => ChangeArchiveState(id, true);

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Restore(Guid id) => ChangeArchiveState(id, false);

    private IActionResult ChangeArchiveState(Guid id, bool archived)
    {
        try
        {
            if (!projects.SetArchived(id, archived)) return NotFound();
            TempData["Success"] = archived ? "Proje arşivlendi." : "Proje arşivden çıkarıldı.";
        }
        catch (DbUpdateException)
        {
            TempData["Error"] = "Proje durumu kaydedilemedi. Lütfen tekrar deneyin.";
        }
        return RedirectToAction(nameof(Details), new { id });
    }
}
