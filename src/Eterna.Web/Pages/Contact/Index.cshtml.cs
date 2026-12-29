using Eterna.Application.Abstractions;
using Eterna.Application.Contacts;
using Eterna.Application.Options;
using Eterna.Web.Content;
using Eterna.Web.Hosting;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;

namespace Eterna.Web.Pages;

[RequestFormLimits(ValueCountLimit = 16, ValueLengthLimit = 5000)]
[RequestSizeLimit(64 * 1024)]
public sealed class ContactIndexModel : PageModel
{
    private readonly IContactSubmissionService _submissions;
    private readonly ContactOptions _contactOptions;

    private readonly IValidator<ContactFormRequest> _validator;
    public ContactIndexModel(IContactSubmissionService submissions, IOptions<ContactOptions> contactOptions,
        IOptions<PublicLaunchOptions> launch, IValidator<ContactFormRequest> validator)
    {
        _submissions = submissions;
        _contactOptions = contactOptions.Value;
        EvaluationMode = launch.Value.EvaluationEnabled;
        EvaluationStorage = EvaluationMode && launch.Value.EvaluationStorageEnabled;
        _validator = validator;
    }

    public bool EvaluationMode { get; }
    public bool EvaluationStorage { get; }
    public bool SubmissionsEnabled => EvaluationMode || _contactOptions.SubmissionsEnabled;

    [BindProperty]
    public string? Name { get; set; }

    [BindProperty]
    public string? Company { get; set; }

    [BindProperty]
    public string? Email { get; set; }

    [BindProperty]
    public string? Phone { get; set; }

    [BindProperty]
    public string? Service { get; set; }

    [BindProperty]
    public string? Budget { get; set; }

    [BindProperty]
    public string? Message { get; set; }

    [BindProperty]
    public string? Website { get; set; }

    public string FormStatus { get; private set; } = ContactFormStatuses.Default;

    public IReadOnlyList<string> Services { get; } = ContactFormValidator.AllowedServices;

    public void OnGet()
    {
        ConfigurePage();
        FormStatus = TempData[ContactFormStatuses.TempDataKey] as string
            ?? ContactFormStatuses.Default;
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        ConfigurePage();
        if (!SubmissionsEnabled)
            return StatusCode(StatusCodes.Status503ServiceUnavailable);

        // Keep binding errors rather than clearing them; domain validation below
        // supplies the remaining field-specific messages.
        if (!ModelState.IsValid)
            return Page();

        var request = new ContactFormRequest
        {
            Name = Name ?? string.Empty,
            Company = Company,
            Email = Email ?? string.Empty,
            Phone = Phone,
            Service = Service ?? string.Empty,
            Budget = Budget,
            Message = Message ?? string.Empty,
            Website = Website
        };

        // Ordinary evaluation validates without storing; the explicit database test stores fictional requests.
        if (EvaluationMode && !EvaluationStorage)
        {
            var validation = await _validator.ValidateAsync(request, cancellationToken);
            if (!string.IsNullOrWhiteSpace(request.Website))
            {
                TempData[ContactFormStatuses.TempDataKey] = ContactFormStatuses.EvaluationSuccess;
                return RedirectToPage("/Contact/Index");
            }
            if (!validation.IsValid)
            {
                foreach (var error in validation.Errors)
                    ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
                return Page();
            }
            TempData[ContactFormStatuses.TempDataKey] = ContactFormStatuses.EvaluationSuccess;
            return RedirectToPage("/Contact/Index");
        }

        if (EvaluationStorage && !string.IsNullOrWhiteSpace(request.Website))
            return BadRequest();

        if (EvaluationStorage && (!request.Email.EndsWith("@example.invalid", StringComparison.OrdinalIgnoreCase)
            || !request.Name.StartsWith("Test ", StringComparison.OrdinalIgnoreCase)
            || !request.Message.StartsWith("TEST ", StringComparison.OrdinalIgnoreCase)))
        {
            ModelState.AddModelError(string.Empty, "Use a Test name, an @example.invalid email and a message beginning TEST.");
            return Page();
        }

        var result = await _submissions.SubmitAsync(
            request,
            new ContactSubmitContext(
                EvaluationStorage ? null : HttpContext.Connection.RemoteIpAddress?.ToString(),
                EvaluationStorage ? null : Request.Headers.UserAgent.ToString()),
            cancellationToken);

        switch (result.Outcome)
        {
            case ContactSubmitOutcome.Disabled:
                return StatusCode(StatusCodes.Status503ServiceUnavailable);
            case ContactSubmitOutcome.Accepted:
                TempData[ContactFormStatuses.TempDataKey] = ContactFormStatuses.Success;
                return RedirectToPage("/Contact/Index");
            case ContactSubmitOutcome.NotificationFailed:
                TempData[ContactFormStatuses.TempDataKey] = ContactFormStatuses.NotificationDelayed;
                return RedirectToPage("/Contact/Index");

            case ContactSubmitOutcome.ValidationFailed:
                foreach (var (key, messages) in result.Errors)
                {
                    foreach (var message in messages)
                    {
                        ModelState.AddModelError(key, message);
                    }
                }

                FormStatus = ContactFormStatuses.Default;
                return Page();

            default:
                FormStatus = ContactFormStatuses.ServerError;
                return Page();
        }
    }

    public bool FieldInvalid(string field)
    {
        return ModelState[field]?.Errors.Count > 0;
    }

    public string? FieldError(string field)
    {
        return ModelState[field]?.Errors.FirstOrDefault()?.ErrorMessage;
    }

    private void ConfigurePage()
    {
        ViewData["Title"] = ContactContent.Title;
        ViewData["Description"] = ContactContent.Description;
        ViewData["CanonicalPath"] = "/contact";
        ViewData["HeaderTheme"] = "paper";
        ViewData["BodyTheme"] = "paper";
        ViewData["MainClass"] = "site-main--inner";
    }
}
