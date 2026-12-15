using System.Data;
using MC.DMS.Domain.Entities;
using MC.DMS.Domain.Interfaces;
using MC.DMS.Domain.ValueObjects;
using Microsoft.Data.SqlClient;

namespace MC.DMS.Infrastructure.Persistence.Repositories;

/// <summary>
/// ADO.NET repository for share link CRUD operations using stored procedures.
/// </summary>
public sealed class ShareLinkRepository : IShareLinkRepository
{
    private readonly IDbConnectionFactory _connectionFactory;

    public ShareLinkRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));
    }

    public async Task<int> CreateAsync(ShareLink shareLink, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_sharelink_insert", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;

        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = shareLink.Id });
        cmd.Parameters.Add(new SqlParameter("@documentId", SqlDbType.Int) { Value = shareLink.DocumentId.Value });
        cmd.Parameters.Add(new SqlParameter("@sharedBy", SqlDbType.Int) { Value = shareLink.SharedBy.Value });
        cmd.Parameters.Add(new SqlParameter("@accessToken", SqlDbType.NVarChar, 500) { Value = shareLink.AccessToken });
        cmd.Parameters.Add(new SqlParameter("@passcodeHash", SqlDbType.NVarChar, 500) { Value = (object?)shareLink.PasscodeHash ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@isRedacted", SqlDbType.Bit) { Value = shareLink.IsRedacted });
        cmd.Parameters.Add(new SqlParameter("@redactedStorageKey", SqlDbType.NVarChar, 500) { Value = (object?)shareLink.RedactedStorageKey?.Value ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@expiresAt", SqlDbType.DateTime2) { Value = shareLink.ExpiresAt });
        cmd.Parameters.Add(new SqlParameter("@maxViews", SqlDbType.Int) { Value = shareLink.MaxViews.HasValue ? shareLink.MaxViews.Value : DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@currentViews", SqlDbType.Int) { Value = shareLink.CurrentViews });
        cmd.Parameters.Add(new SqlParameter("@isActive", SqlDbType.Bit) { Value = shareLink.IsActive });
        cmd.Parameters.Add(new SqlParameter("@createdAt", SqlDbType.DateTime2) { Value = shareLink.CreatedAt });
        cmd.Parameters.Add(new SqlParameter("@targetAudienceType", SqlDbType.NVarChar, 30) { Value = shareLink.TargetAudienceType });
        cmd.Parameters.Add(new SqlParameter("@allowedUserIds", SqlDbType.NVarChar, -1) { Value = (object?)shareLink.AllowedUserIds ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@allowedRoleIds", SqlDbType.NVarChar, -1) { Value = (object?)shareLink.AllowedRoleIds ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@recipientPhone", SqlDbType.NVarChar, 20) { Value = (object?)shareLink.RecipientPhone ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@recipientEmail", SqlDbType.NVarChar, 150) { Value = (object?)shareLink.RecipientEmail ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@requireAuth", SqlDbType.Bit) { Value = shareLink.RequireAuth });
        cmd.Parameters.Add(new SqlParameter("@requireOtp", SqlDbType.Bit) { Value = shareLink.RequireOtp });
        cmd.Parameters.Add(new SqlParameter("@allowDownload", SqlDbType.Bit) { Value = shareLink.AllowDownload });
        cmd.Parameters.Add(new SqlParameter("@allowPrint", SqlDbType.Bit) { Value = shareLink.AllowPrint });

        var result = await cmd.ExecuteScalarAsync(ct);
        return Convert.ToInt32(result)!;
    }

    public async Task<ShareLink?> GetByTokenAsync(string accessToken, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateReadOnlyConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_sharelink_get_by_token", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@accessToken", SqlDbType.NVarChar, 500) { Value = accessToken });

        await using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SingleRow, ct);
        if (await reader.ReadAsync(ct))
        {
            return MapShareLink(reader);
        }

        return null;
    }

    public async Task<bool> DeactivateAsync(int shareLinkId, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_sharelink_deactivate", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = shareLinkId });

        var affected = await cmd.ExecuteNonQueryAsync(ct);
        return affected > 0;
    }

    public async Task<bool> IncrementViewsAsync(int shareLinkId, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateConnectionAsync(ct);
        await using var cmd = new SqlCommand("sp_sharelink_increment_views", (SqlConnection)connection);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = shareLinkId });

        var affected = await cmd.ExecuteNonQueryAsync(ct);
        return affected > 0;
    }

    private static ShareLink MapShareLink(SqlDataReader reader)
    {
        var id = reader.GetInt32(reader.GetOrdinal("uid"));
        var documentId = new DocumentId(reader.GetInt32(reader.GetOrdinal("udocument_id")));
        var sharedBy = new UserId(reader.GetInt32(reader.GetOrdinal("ushared_by")));
        var accessToken = reader.GetString(reader.GetOrdinal("saccess_token"));

        var passcodeHashOrdinal = reader.GetOrdinal("spasscode_hash");
        string? passcodeHash = reader.IsDBNull(passcodeHashOrdinal)
            ? null
            : reader.GetString(passcodeHashOrdinal);

        var isRedacted = reader.GetBoolean(reader.GetOrdinal("bis_redacted"));

        var redactedKeyOrdinal = reader.GetOrdinal("sredacted_storage_key");
        StorageKey? redactedStorageKey = reader.IsDBNull(redactedKeyOrdinal)
            ? null
            : new StorageKey(reader.GetString(redactedKeyOrdinal));

        var expiresAt = reader.GetDateTime(reader.GetOrdinal("dtexpires_at"));

        var maxViewsOrdinal = reader.GetOrdinal("imax_views");
        int? maxViews = reader.IsDBNull(maxViewsOrdinal)
            ? null
            : reader.GetInt32(maxViewsOrdinal);

        var currentViews = reader.GetInt32(reader.GetOrdinal("icurrent_views"));
        var isActive = reader.GetBoolean(reader.GetOrdinal("bis_active"));
        var createdAt = reader.GetDateTime(reader.GetOrdinal("dtcreated_at"));

        // Audience & View-Only Controls
        var targetAudience = GetSafeString(reader, "sTargetAudienceType") ?? "ANYONE_WITH_PASSCODE";
        var allowedUserIds = GetSafeString(reader, "jsAllowedUserIds");
        var allowedRoleIds = GetSafeString(reader, "jsAllowedRoleIds");
        var recipientPhone = GetSafeString(reader, "sRecipientPhone");
        var recipientEmail = GetSafeString(reader, "sRecipientEmail");
        var requireAuth = GetSafeBool(reader, "bRequireAuth", true);
        var requireOtp = GetSafeBool(reader, "bRequireOtp", false);
        var allowDownload = GetSafeBool(reader, "bAllowDownload", false);
        var allowPrint = GetSafeBool(reader, "bAllowPrint", false);

        return ShareLink.Reconstitute(
            id, documentId, sharedBy, accessToken,
            passcodeHash, isRedacted, redactedStorageKey,
            expiresAt, maxViews, currentViews, isActive, createdAt,
            targetAudience, allowedUserIds, allowedRoleIds,
            recipientPhone, recipientEmail, requireAuth, requireOtp,
            allowDownload, allowPrint);
    }

    private static string? GetSafeString(SqlDataReader reader, string columnName)
    {
        try
        {
            var ord = reader.GetOrdinal(columnName);
            return reader.IsDBNull(ord) ? null : reader.GetString(ord);
        }
        catch { return null; }
    }

    private static bool GetSafeBool(SqlDataReader reader, string columnName, bool defaultValue)
    {
        try
        {
            var ord = reader.GetOrdinal(columnName);
            return reader.IsDBNull(ord) ? defaultValue : reader.GetBoolean(ord);
        }
        catch { return defaultValue; }
    }
}
