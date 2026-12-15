using MC.DMS.Domain.ValueObjects;

namespace MC.DMS.Domain.Entities;

/// <summary>
/// Represents a comment on a document.
/// </summary>
public class DocumentComment
{
    public int Id { get; private set; }
    public DocumentId DocumentId { get; private set; }
    public UserId UserId { get; private set; }
    public string CommentText { get; private set; } = default!;
    public DateTime CreatedAt { get; private set; }

    private DocumentComment() { }

    /// <summary>
    /// Creates a new DocumentComment with domain validation.
    /// </summary>
    public static DocumentComment Create(DocumentId documentId, UserId userId, string commentText)
    {
        if (string.IsNullOrWhiteSpace(commentText))
            throw new ArgumentException("Comment text cannot be empty.", nameof(commentText));

        if (commentText.Length > 2000)
            throw new ArgumentException("Comment text cannot exceed 2000 characters.", nameof(commentText));

        return new DocumentComment
        {
            Id = 0,
            DocumentId = documentId,
            UserId = userId,
            CommentText = commentText.Trim(),
            CreatedAt = DateTime.UtcNow
        };
    }

    /// <summary>
    /// Reconstitutes a DocumentComment from persistence.
    /// </summary>
    public static DocumentComment Reconstitute(
        int id, DocumentId documentId, UserId userId, string commentText, DateTime createdAt)
    {
        return new DocumentComment
        {
            Id = id,
            DocumentId = documentId,
            UserId = userId,
            CommentText = commentText,
            CreatedAt = createdAt
        };
    }
}
