namespace MC.DMS.Domain.ValueObjects;

/// <summary>
/// Strongly-typed identifier for Department entities.
/// </summary>
public readonly record struct DepartmentId(int Value)
{
    

    public static implicit operator int(DepartmentId id) => id.Value;
    public static implicit operator DepartmentId(int value) => new(value);

    public override string ToString() => Value.ToString();
}
