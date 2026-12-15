using MC.DMS.Application.Models;
using MC.DMS.Application.Interfaces;
using MC.DMS.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MC.DMS.Api.Controllers.V1;

/// <summary>
/// Public endpoint for accessing shared documents by token.
/// No authentication required — external users use this to view shared documents.
/// Requirements: 13.3, 13.4, 13.5
/// </summary>
[ApiController]
[Route("api/v1/[controller]")]
[AllowAnonymous]
public class SharedController : ControllerBase
{
    private readonly IDocumentService _documentService;
    private readonly IDocumentAuditService _documentAuditService;
    private readonly ILogger<SharedController> _logger;

    public SharedController(
        IDocumentService documentService,
        IDocumentAuditService documentAuditService,
        ILogger<SharedController> logger)
    {
        _documentService = documentService;
        _documentAuditService = documentAuditService;
        _logger = logger;
    }

    private (string ip, string location) GetClientLocation()
    {
        var forwardedFor = Request.Headers["X-Forwarded-For"].FirstOrDefault();
        string ip = "0.0.0.0";
        if (!string.IsNullOrEmpty(forwardedFor))
        {
            var firstIp = forwardedFor.Split(',', StringSplitOptions.TrimEntries)[0];
            if (System.Net.IPAddress.TryParse(firstIp, out _)) ip = firstIp;
        }
        else if (HttpContext.Connection.RemoteIpAddress != null)
        {
            ip = HttpContext.Connection.RemoteIpAddress.ToString();
        }

        double? lat = double.TryParse(Request.Headers["X-Client-Geo-Lat"].FirstOrDefault(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var parsedLat) ? parsedLat : null;
        double? lon = double.TryParse(Request.Headers["X-Client-Geo-Long"].FirstOrDefault(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var parsedLon) ? parsedLon : null;
        double? acc = double.TryParse(Request.Headers["X-Client-Geo-Accuracy"].FirstOrDefault(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var parsedAcc) ? parsedAcc : null;

        var loc = DocumentAuditService.ResolveAccessLocation(ip, lat, lon, acc);
        return (ip, loc);
    }

    /// <summary>
    /// Access a shared document by token. Verifies passcode + OTP (if required),
    /// checks expiration, increments view counter, and returns view-only document with watermark.
    /// </summary>
    /// <param name="token">The share link access token.</param>
    /// <param name="request">Optional passcode and OTP for protected links.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>View-only document access info with watermark overlay details.</returns>
    [HttpGet("{token}")]
    [ProducesResponseType(typeof(SharedDocumentAccessResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status410Gone)]
    public async Task<IActionResult> AccessSharedDocument(
        [FromRoute] string token,
        [FromQuery] string? passcode = null,
        [FromQuery] string? otp = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/validation-error",
                title: "Invalid Token",
                detail: "A valid share token is required.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        _logger.LogInformation("Shared document access attempt for token: {TokenPrefix}...",
            token.Length > 8 ? token[..8] : token);

        int? callerUserId = null;
        int? callerRoleId = null;
        if (User.Identity?.IsAuthenticated == true)
        {
            var sub = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? User.FindFirst("sub")?.Value;
            if (int.TryParse(sub, out var uid)) callerUserId = uid;

            var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value ?? User.FindFirst("role")?.Value;
            if (int.TryParse(role, out var rid)) callerRoleId = rid;
        }

        var result = await _documentService.AccessSharedDocumentAsync(token, passcode, otp, callerUserId, callerRoleId, ct);

        if (result.IsFailure)
        {
            return MapErrorToResponse(result.Error!);
        }

        var (clientIp, clientLoc) = GetClientLocation();
        _ = _documentAuditService.LogActionAsync(
            documentId: result.Value.DocumentId,
            documentNumber: result.Value.DocumentNumber,
            userId: callerUserId,
            userName: callerUserId.HasValue ? $"User #{callerUserId}" : "External Shared Recipient",
            userRole: callerRoleId.HasValue ? ((MC.DMS.Domain.Enums.UserRole)callerRoleId.Value).ToString() : "Guest",
            zoneName: null,
            departmentName: null,
            actionType: "SHARED_DOC_VIEW",
            actionDescription: $"Accessed shared link for document '{result.Value.Filename}' (Views: {result.Value.CurrentViews}).",
            ipAddress: clientIp,
            userAgent: Request.Headers.UserAgent.ToString(),
            locationOrBranch: clientLoc,
            accessChannel: "ExternalShareLink",
            ct: CancellationToken.None);

        return Ok(result.Value);
    }

    /// <summary>
    /// Send OTP to the recipient's phone number for an external shared link via WhatsApp/SMS.
    /// </summary>
    [HttpPost("{token}/send-otp")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> SendShareOtp([FromRoute] string token, CancellationToken ct)
    {
        var result = await _documentService.SendShareLinkOtpAsync(token, ct);
        if (result.IsFailure)
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/otp-failed",
                title: "OTP Delivery Failed",
                detail: result.Error,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return Ok(new { message = "OTP has been dispatched to the registered mobile number via WhatsApp." });
    }

    /// <summary>
    /// Stream decrypted document content for inline viewing in the shared viewer.
    /// Returns Content-Disposition: inline.
    /// </summary>
    [HttpGet("{token}/content")]
    [ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetSharedContent(
        [FromRoute] string token,
        [FromQuery] string? passcode = null,
        [FromQuery] string? otp = null,
        CancellationToken ct = default)
    {
        int? callerUserId = null;
        int? callerRoleId = null;
        if (User.Identity?.IsAuthenticated == true)
        {
            var sub = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? User.FindFirst("sub")?.Value;
            if (int.TryParse(sub, out var uid)) callerUserId = uid;

            var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value ?? User.FindFirst("role")?.Value;
            if (int.TryParse(role, out var rid)) callerRoleId = rid;
        }

        var result = await _documentService.GetSharedDocumentFileAsync(token, passcode, otp, callerUserId, callerRoleId, isDownloadAttempt: false, ct);
        if (result.IsFailure)
        {
            return MapErrorToResponse(result.Error!);
        }

        Response.Headers.ContentDisposition = new Microsoft.Net.Http.Headers.ContentDispositionHeaderValue("inline")
        {
            FileName = result.Value.Filename
        }.ToString();

        return File(result.Value.FileStream, result.Value.MimeType);
    }

    /// <summary>
    /// Download shared document file as attachment. Strictly prohibited if AllowDownload is false.
    /// </summary>
    [HttpGet("{token}/download")]
    [ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> DownloadSharedFile(
        [FromRoute] string token,
        [FromQuery] string? passcode = null,
        [FromQuery] string? otp = null,
        CancellationToken ct = default)
    {
        int? callerUserId = null;
        int? callerRoleId = null;
        if (User.Identity?.IsAuthenticated == true)
        {
            var sub = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? User.FindFirst("sub")?.Value;
            if (int.TryParse(sub, out var uid)) callerUserId = uid;

            var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value ?? User.FindFirst("role")?.Value;
            if (int.TryParse(role, out var rid)) callerRoleId = rid;
        }

        var result = await _documentService.GetSharedDocumentFileAsync(token, passcode, otp, callerUserId, callerRoleId, isDownloadAttempt: true, ct);
        if (result.IsFailure)
        {
            return MapErrorToResponse(result.Error!);
        }

        var (dlIp, dlLoc) = GetClientLocation();
        _ = _documentAuditService.LogActionAsync(
            documentId: 0,
            documentNumber: null,
            userId: callerUserId,
            userName: callerUserId.HasValue ? $"User #{callerUserId}" : "External Shared Recipient",
            userRole: callerRoleId.HasValue ? ((MC.DMS.Domain.Enums.UserRole)callerRoleId.Value).ToString() : "Guest",
            zoneName: null,
            departmentName: null,
            actionType: "SHARED_DOC_DOWNLOAD",
            actionDescription: $"Downloaded shared document '{result.Value.Filename}'.",
            ipAddress: dlIp,
            userAgent: Request.Headers.UserAgent.ToString(),
            locationOrBranch: dlLoc,
            accessChannel: "ExternalShareLink",
            ct: CancellationToken.None);

        return File(result.Value.FileStream, result.Value.MimeType, result.Value.Filename);
    }

    /// <summary>
    /// Maps domain error messages to appropriate HTTP Problem Details responses.
    /// </summary>
    private ObjectResult MapErrorToResponse(string error)
    {
        // Authentication Required
        if (error.Contains("Authentication required", StringComparison.OrdinalIgnoreCase))
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/authentication-required",
                title: "Authentication Required",
                detail: error,
                statusCode: StatusCodes.Status401Unauthorized);
        }

        // Not found
        if (error.Contains("not found", StringComparison.OrdinalIgnoreCase))
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/share-link-not-found",
                title: "Share Link Not Found",
                detail: error,
                statusCode: StatusCodes.Status404NotFound);
        }

        // Expired
        if (error.Contains("expired", StringComparison.OrdinalIgnoreCase))
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/share-link-expired",
                title: "Share Link Expired",
                detail: error,
                statusCode: StatusCodes.Status410Gone);
        }

        // Max views exceeded
        if (error.Contains("maximum number of views", StringComparison.OrdinalIgnoreCase))
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/share-link-max-views",
                title: "View Limit Reached",
                detail: error,
                statusCode: StatusCodes.Status410Gone);
        }

        // Deactivated
        if (error.Contains("deactivated", StringComparison.OrdinalIgnoreCase))
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/share-link-deactivated",
                title: "Share Link Deactivated",
                detail: error,
                statusCode: StatusCodes.Status410Gone);
        }

        // Passcode / OTP / Access denied
        if (error.Contains("passcode", StringComparison.OrdinalIgnoreCase) ||
            error.Contains("OTP", StringComparison.OrdinalIgnoreCase) ||
            error.Contains("access denied", StringComparison.OrdinalIgnoreCase))
        {
            return Problem(
                type: "https://mc-ludhiana-dms.gov.in/errors/share-access-denied",
                title: "Access Denied",
                detail: error,
                statusCode: StatusCodes.Status403Forbidden);
        }

        // Generic error
        return Problem(
            type: "https://mc-ludhiana-dms.gov.in/errors/share-access-failed",
            title: "Access Failed",
            detail: error,
            statusCode: StatusCodes.Status400BadRequest);
    }
}
