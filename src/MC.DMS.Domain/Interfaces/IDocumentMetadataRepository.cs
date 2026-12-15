namespace MC.DMS.Domain.Interfaces;

public class DocumentMetadataFieldRecord
{
    public int MetadataFieldId { get; set; }
    public string FieldName { get; set; } = string.Empty;
    public string FieldLabel { get; set; } = string.Empty;
    public string DataType { get; set; } = "text";
    public string? Placeholder { get; set; }
    public string? ValidationRegex { get; set; }
    public int? MaxLength { get; set; }
    public bool IsRequired { get; set; }
    public int DisplayOrder { get; set; }
    public string? CurrentValue { get; set; }
}

public class DocumentMetadataValueDto
{
    public int FieldId { get; set; }
    public string? Value { get; set; }
}

public interface IDocumentMetadataRepository
{
    Task<IReadOnlyList<DocumentMetadataFieldRecord>> GetDefinitionAsync(int docId, int? categoryId = null, CancellationToken ct = default);
    Task<bool> SaveValuesAsync(int docId, int userId, IEnumerable<DocumentMetadataValueDto> values, CancellationToken ct = default);
    Task<bool> SubmitToQcAsync(int docId, int userId, string? remarks = null, CancellationToken ct = default);
}
