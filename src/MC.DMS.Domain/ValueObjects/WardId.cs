namespace MC.DMS.Domain.ValueObjects;

/// <summary>
/// Strongly-typed identifier for Ward entities.
/// </summary>
public readonly record struct WardId(int Value)
{
    

    public static implicit operator int(WardId id) => id.Value;
    public static implicit operator WardId(int value) => new(value);

    public override string ToString() => Value.ToString();
}
