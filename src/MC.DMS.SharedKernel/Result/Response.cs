namespace MC.DMS.SharedKernel.Result;

/// <summary>
/// Simple response model with HTTP-like Status code and Message.
/// Used by direct notification services (email, WhatsApp).
/// </summary>
public class Response
{
    public int Status { get; set; }
    public string Message { get; set; } = string.Empty;
}
