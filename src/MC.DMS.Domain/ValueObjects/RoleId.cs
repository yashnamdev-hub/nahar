namespace MC.DMS.Domain.ValueObjects;

/// <summary>
/// Strongly-typed identifier for Role entities.
/// </summary>
public readonly record struct RoleId(int Value)
{
    

    public static implicit operator int(RoleId id) => id.Value;
    public static implicit operator RoleId(int value) => new(value);

    public override string ToString() => Value.ToString();
}
