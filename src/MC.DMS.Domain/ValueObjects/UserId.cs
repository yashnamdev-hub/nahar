namespace MC.DMS.Domain.ValueObjects;

/// <summary>
/// Strongly-typed identifier for User entities.
/// </summary>
public readonly record struct UserId(int Value)
{
    

    public static implicit operator int(UserId id) => id.Value;
    public static implicit operator UserId(int value) => new(value);

    public override string ToString() => Value.ToString();
}
