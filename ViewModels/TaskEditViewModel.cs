using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using WorkFlow.Mvc.Models;

namespace WorkFlow.Mvc.ViewModels;

public class TaskEditViewModel : TaskFormViewModel
{
    [BindNever] public Guid Id { get; set; }
    [BindNever, ValidateNever] public string Code { get; set; } = string.Empty;
    [BindNever] public Guid? ProjectId { get; set; }
    [BindNever] public Project? Project { get; set; }
}
