namespace MC.DMS.Domain.ValueObjects;

/// <summary>
/// Strongly-typed identifier for Document entities.
/// </summary>
public readonly record struct DocumentId(int Value)
{
    

    public static implicit operator int(DocumentId id) => id.Value;
    public static implicit operator DocumentId(int value) => new(value);

    public override string ToString() => Value.ToString();
}
