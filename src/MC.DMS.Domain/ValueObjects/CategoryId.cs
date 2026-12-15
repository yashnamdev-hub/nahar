namespace MC.DMS.Domain.ValueObjects;

/// <summary>
/// Strongly-typed identifier for Category entities.
/// </summary>
public readonly record struct CategoryId(int Value)
{
    

    public static implicit operator int(CategoryId id) => id.Value;
    public static implicit operator CategoryId(int value) => new(value);

    public override string ToString() => Value.ToString();
}
