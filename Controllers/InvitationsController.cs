using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WorkFlow.Mvc.Interfaces;

namespace WorkFlow.Mvc.Controllers;

[Authorize]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class InvitationsController(ICollaborationService collaboration) : Controller
{
    [HttpGet] public IActionResult Index() => View(collaboration.GetMyInvitations());
    [HttpPost, ValidateAntiForgeryToken] public IActionResult Accept(Guid id) => Respond(id, true);
    [HttpPost, ValidateAntiForgeryToken] public IActionResult Reject(Guid id) => Respond(id, false);

    private IActionResult Respond(Guid id, bool accept)
    {
        if (!collaboration.Respond(id, accept)) return NotFound();
        TempData["Success"] = accept ? "Proje daveti kabul edildi." : "Proje daveti reddedildi.";
        return RedirectToAction(nameof(Index));
    }
}
