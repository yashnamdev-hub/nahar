using FluentValidation;
using MC.DMS.Application.Models;

namespace MC.DMS.Application.Validators;

/// <summary>
/// Validates UploadDocumentCommand fields before handler execution.
/// </summary>
public sealed class UploadDocumentCommandValidator : AbstractValidator<UploadDocumentCommand>
{
    private static readonly string[] AllowedExtensions = [".pdf", ".docx", ".jpg", ".png", ".tiff"];
    private const long MaxFileSizeBytes = 2048L * 1024 * 1024; // 2 GB

    public UploadDocumentCommandValidator()
    {
        RuleFor(x => x.Title)
            .NotEmpty().WithMessage("Document title is required.")
            .MaximumLength(255).WithMessage("Document title cannot exceed 255 characters.");

        RuleFor(x => x.Filename)
            .NotEmpty().WithMessage("Filename is required.")
            .Must(HaveAllowedExtension)
            .WithMessage($"File format not supported. Allowed formats: {string.Join(", ", AllowedExtensions)}.");

        RuleFor(x => x.FileSizeBytes)
            .GreaterThan(0).WithMessage("File size must be greater than zero.")
            .LessThanOrEqualTo(MaxFileSizeBytes).WithMessage("File size cannot exceed 2 GB.");

        RuleFor(x => x.ContentType)
            .NotEmpty().WithMessage("Content type is required.");

        When(x => string.IsNullOrWhiteSpace(x.FileNumber), () =>
        {
            RuleFor(x => x.CategoryId)
                .NotEqual(0).WithMessage("Category is required.");

            RuleFor(x => x.DepartmentId)
                .NotEqual(0).WithMessage("Department is required.");

            RuleFor(x => x.ZoneId)
                .NotEqual(0).WithMessage("Zone is required.");
        });

        RuleFor(x => x.UploadedByUserId)
            .NotEqual(0).WithMessage("Uploader user ID is required.");

        RuleFor(x => x.FileStream)
            .NotNull().WithMessage("File content is required.");
    }

    private static bool HaveAllowedExtension(string filename)
    {
        if (string.IsNullOrWhiteSpace(filename))
            return false;

        var extension = Path.GetExtension(filename);
        return !string.IsNullOrEmpty(extension) &&
               AllowedExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase);
    }
}
