namespace MC.DMS.Domain.ValueObjects;

/// <summary>
/// Strongly-typed identifier for Zone entities.
/// </summary>
public readonly record struct ZoneId(int Value)
{
    

    public static implicit operator int(ZoneId id) => id.Value;
    public static implicit operator ZoneId(int value) => new(value);

    public override string ToString() => Value.ToString();
}
