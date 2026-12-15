namespace MC.DMS.Application.Models;

/// <summary>
/// Response from a successful login initiation containing 2FA session info.
/// </summary>
public sealed record LoginResponse(
    Guid SessionId,
    string MaskedContact,
    string Channel);
