using MC.DMS.Domain.ValueObjects;

namespace MC.DMS.Domain.Entities;

/// <summary>
/// Represents a tag associated with a document.
/// </summary>
public class DocumentTag
{
    public int Id { get; private set; }
    public DocumentId DocumentId { get; private set; }
    public string TagName { get; private set; } = default!;

    private DocumentTag() { }

    /// <summary>
    /// Creates a new DocumentTag with domain validation.
    /// </summary>
    public static DocumentTag Create(DocumentId documentId, string tagName)
    {
        if (string.IsNullOrWhiteSpace(tagName))
            throw new ArgumentException("Tag name cannot be empty.", nameof(tagName));

        if (tagName.Length > 50)
            throw new ArgumentException("Tag name cannot exceed 50 characters.", nameof(tagName));

        return new DocumentTag
        {
            Id = 0,
            DocumentId = documentId,
            TagName = tagName.Trim().ToLowerInvariant()
        };
    }

    /// <summary>
    /// Reconstitutes a DocumentTag from persistence.
    /// </summary>
    public static DocumentTag Reconstitute(int id, DocumentId documentId, string tagName)
    {
        return new DocumentTag
        {
            Id = id,
            DocumentId = documentId,
            TagName = tagName
        };
    }
}
