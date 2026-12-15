namespace MC.DMS.Domain.ValueObjects;

/// <summary>
/// Value object wrapping a MinIO object storage path.
/// Ensures the key is non-empty.
/// </summary>
public readonly record struct StorageKey
{
    public string Value { get; }

    public StorageKey(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException("Storage key cannot be empty.", nameof(value));

        Value = value.Trim();
    }

    public static implicit operator string(StorageKey key) => key.Value;
    public static explicit operator StorageKey(string value) => new(value);

    public override string ToString() => Value;
}
