namespace MC.DMS.Domain.ValueObjects;

/// <summary>
/// Strongly-typed identifier for DeedRecord entities.
/// </summary>
public readonly record struct DeedId(int Value)
{
    

    public static implicit operator int(DeedId id) => id.Value;
    public static implicit operator DeedId(int value) => new(value);

    public override string ToString() => Value.ToString();
}
