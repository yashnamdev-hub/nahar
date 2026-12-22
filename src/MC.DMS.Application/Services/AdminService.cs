using System.Text.RegularExpressions;
using MC.DMS.Application.Models;
using MC.DMS.Application.Interfaces;
using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Constants;
using MC.DMS.SharedKernel.Pagination;
using MC.DMS.SharedKernel.Result;

namespace MC.DMS.Application.Services;

/// <summary>
/// Implements all system administration operations, consolidating the former
/// 14 Admin CommandHandlers and QueryHandlers into one cohesive service.
/// </summary>
public sealed class AdminService : IAdminService
{
    private readonly IUserRepository _userRepository;
    private readonly ICategoryRepository _categoryRepository;
    private readonly ISubCategoryRepository _subCategoryRepository;
    private readonly IDepartmentRepository _departmentRepository;
    private readonly IWardRepository _wardRepository;
    private readonly IZoneRepository _zoneRepository;
    private readonly IIpWhitelistRepository _ipWhitelistRepository;
    private readonly IRetentionPolicyRepository _retentionPolicyRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly INotificationService _notificationService;
    private readonly ISessionService _sessionService;

    public AdminService(
        IUserRepository userRepository,
        ICategoryRepository categoryRepository,
        ISubCategoryRepository subCategoryRepository,
        IDepartmentRepository departmentRepository,
        IWardRepository wardRepository,
        IZoneRepository zoneRepository,
        IIpWhitelistRepository ipWhitelistRepository,
        IRetentionPolicyRepository retentionPolicyRepository,
        IPasswordHasher passwordHasher,
        INotificationService notificationService,
        ISessionService sessionService)
    {
        _userRepository = userRepository;
        _categoryRepository = categoryRepository;
        _subCategoryRepository = subCategoryRepository;
        _departmentRepository = departmentRepository;
        _wardRepository = wardRepository;
        _zoneRepository = zoneRepository;
        _ipWhitelistRepository = ipWhitelistRepository;
        _retentionPolicyRepository = retentionPolicyRepository;
        _passwordHasher = passwordHasher;
        _notificationService = notificationService;
        _sessionService = sessionService;
    }

    // ─── Users ──────────────────────────────────────────────────────────────────

    /// <inheritdoc/>
    public async Task<Result<PagedResult<UserRecord>>> GetUsersAsync(
        PaginationParams pagination, int requestedBy, int? callerZoneId,
        bool isZonalAdmin, int? filterZoneId, int? filterDepartmentId, int? filterRoleId,
        bool? filterIsActive, string? searchText, CancellationToken ct = default)
    {
        // Build filter — automatically apply zone scoping for Zonal_Admin; allow Super_Admin to filter by zone
        var effectiveZoneId = isZonalAdmin ? callerZoneId : filterZoneId;

        var filter = new UserFilterParams
        {
            ZoneId = effectiveZoneId,
            DepartmentId = filterDepartmentId,
            RoleId = filterRoleId,
            IsActive = filterIsActive,
            SearchText = searchText
        };

        var result = await _userRepository.GetPagedAsync(pagination, filter, ct);
        return Result<PagedResult<UserRecord>>.Success(result);
    }

    /// <inheritdoc/>
    public async Task<Result<CreateUserResult>> CreateUserAsync(
        string username, string email, string? phone, string? whatsappNumber,
        string? password, int roleId, int? departmentId, int? zoneId,
        string fullName, string languagePreference, int createdBy,
        int? callerRoleId = null,
        CancellationToken ct = default)
    {
        // 0. Defense-in-depth Input Validation & Normalization
        if (string.IsNullOrWhiteSpace(username))
            return Result<CreateUserResult>.Failure("Username is required.");
        if (username.Any(char.IsWhiteSpace))
            return Result<CreateUserResult>.Failure("Username cannot contain spaces.");

        var trimmedUsername = username.Trim();
        if (trimmedUsername.Length < ValidationConstants.UsernameMinLength || trimmedUsername.Length > ValidationConstants.UsernameMaxLength)
            return Result<CreateUserResult>.Failure($"Username must be between {ValidationConstants.UsernameMinLength} and {ValidationConstants.UsernameMaxLength} characters.");
        if (!Regex.IsMatch(trimmedUsername, ValidationConstants.UsernameRegexPattern))
            return Result<CreateUserResult>.Failure("Username can only contain letters, numbers, dots, hyphens, and underscores.");

        if (string.IsNullOrWhiteSpace(fullName))
            return Result<CreateUserResult>.Failure("Full name is required and cannot be only spaces.");

        var trimmedFullName = fullName.Trim();
        if (trimmedFullName.Length < ValidationConstants.FullNameMinLength || trimmedFullName.Length > ValidationConstants.FullNameMaxLength)
            return Result<CreateUserResult>.Failure($"Full name must be between {ValidationConstants.FullNameMinLength} and {ValidationConstants.FullNameMaxLength} characters.");

        if (string.IsNullOrWhiteSpace(email))
            return Result<CreateUserResult>.Failure("Email is required.");
        if (email.Any(char.IsWhiteSpace))
            return Result<CreateUserResult>.Failure("Email cannot contain spaces.");

        var trimmedEmail = email.Trim().ToLowerInvariant();
        if (trimmedEmail.Length > ValidationConstants.EmailMaxLength)
            return Result<CreateUserResult>.Failure($"Email cannot exceed {ValidationConstants.EmailMaxLength} characters.");
        if (!Regex.IsMatch(trimmedEmail, ValidationConstants.EmailRegexPattern, RegexOptions.IgnoreCase))
            return Result<CreateUserResult>.Failure("Invalid email address format.");

        if (!string.IsNullOrWhiteSpace(phone))
        {
            var trimmedPhone = phone.Trim();
            if (trimmedPhone.Any(char.IsWhiteSpace))
                return Result<CreateUserResult>.Failure("Phone number cannot contain spaces.");
            if (trimmedPhone.Length != ValidationConstants.PhoneLength || !Regex.IsMatch(trimmedPhone, ValidationConstants.PhoneRegexPattern))
                return Result<CreateUserResult>.Failure($"Phone number must be a valid {ValidationConstants.PhoneLength}-digit number.");
        }

        if (!string.IsNullOrWhiteSpace(whatsappNumber))
        {
            var trimmedWhatsapp = whatsappNumber.Trim();
            if (trimmedWhatsapp.Any(char.IsWhiteSpace))
                return Result<CreateUserResult>.Failure("WhatsApp number cannot contain spaces.");
            if (trimmedWhatsapp.Length != ValidationConstants.WhatsappLength || !Regex.IsMatch(trimmedWhatsapp, ValidationConstants.PhoneRegexPattern))
                return Result<CreateUserResult>.Failure($"WhatsApp number must be a valid {ValidationConstants.WhatsappLength}-digit number.");
        }

        // 1. Enforce Role Hierarchy
        // Super Admin = 5 (or 1 in frontend). System Admin / Zonal Admin = 4. Department Head = 3. Staff = 2. Operator = 1.
        bool isCallerSuperAdmin = callerRoleId.HasValue && (callerRoleId.Value == 5 || callerRoleId.Value == 1);
        if (roleId == 5 && callerRoleId.HasValue && !isCallerSuperAdmin)
        {
            return Result<CreateUserResult>.Failure("System Administrators cannot create Super Admin users. Only a Super Admin can create another Super Admin.");
        }
        if (!isCallerSuperAdmin && callerRoleId.HasValue && callerRoleId.Value < 5 && roleId >= callerRoleId.Value)
        {
            return Result<CreateUserResult>.Failure("You can only create users with roles lower than your own role level.");
        }

        // 2. Check if username already exists
        var existingUser = await _userRepository.GetByUsernameAsync(trimmedUsername, ct);
        if (existingUser is not null)
            return Result<CreateUserResult>.Failure("A user with this username already exists.");

        // 3. Password handling & temporary password generation
        bool temporaryPasswordGenerated = false;
        string effectivePassword = password ?? string.Empty;
        if (string.IsNullOrWhiteSpace(effectivePassword))
        {
            effectivePassword = GenerateTemporaryPassword();
            temporaryPasswordGenerated = true;
        }

        // 4. Normalize phone numbers (+91 for Indian 10-digit numbers)
        string? normalizedPhone = NormalizePhoneNumber(phone);
        string? normalizedWhatsapp = NormalizePhoneNumber(whatsappNumber ?? phone);

        // Hash the password
        var (hash, salt) = _passwordHasher.Hash(effectivePassword);

        var userId = await _userRepository.CreateAsync(new CreateUserParams
        {
            Username = trimmedUsername,
            Email = trimmedEmail,
            Phone = normalizedPhone,
            WhatsappNumber = normalizedWhatsapp,
            PasswordHash = hash,
            PasswordSalt = salt,
            RoleId = roleId,
            DepartmentId = departmentId,
            ZoneId = zoneId,
            FullName = trimmedFullName,
            LanguagePreference = languagePreference,
            PasswordExpiresAt = temporaryPasswordGenerated ? DateTime.UtcNow.AddHours(24) : DateTime.UtcNow.AddDays(90)
        }, ct);

        // 5. Asynchronous Notification Queueing (Fire & Forget to avoid blocking API user creation)
        bool whatsAppQueued = false;
        bool emailQueued = false;

        if (!string.IsNullOrWhiteSpace(normalizedWhatsapp))
        {
            whatsAppQueued = true;
            _ = Task.Run(async () =>
            {
                try
                {
                    await _notificationService.SendAsync(
                        userId, "whatsapp", "UserCredentials",
                        new Dictionary<string, string>
                        {
                            ["username"] = username,
                            ["password"] = effectivePassword,
                            ["fullName"] = fullName,
                            ["loginUrl"] = "http://156.238.99.122/auth/login"
                        }, CancellationToken.None);
                }
                catch
                {
                    // Swallowed in background task to ensure user creation is never rolled back
                }
            }, CancellationToken.None);
        }

        if (!string.IsNullOrWhiteSpace(email))
        {
            emailQueued = true;
            _ = Task.Run(async () =>
            {
                try
                {
                    await _notificationService.SendAsync(
                        userId, "email", "UserCredentials",
                        new Dictionary<string, string>
                        {
                            ["username"] = username,
                            ["password"] = effectivePassword,
                            ["fullName"] = fullName,
                            ["loginUrl"] = "http://156.238.99.122/auth/login"
                        }, CancellationToken.None);
                }
                catch
                {
                    // Swallowed in background task
                }
            }, CancellationToken.None);
        }

        return Result<CreateUserResult>.Success(new CreateUserResult(
            UserId: userId,
            TemporaryPasswordGenerated: temporaryPasswordGenerated,
            WhatsAppQueued: whatsAppQueued,
            EmailQueued: emailQueued
        ));
    }

    private static string GenerateTemporaryPassword()
    {
        const string uppers = "ABCDEFGHJKLMNPQRSTUVWXYZ";
        const string lowers = "abcdefghijkmnpqrstuvwxyz";
        const string digits = "23456789";
        const string specials = "@#$!%";
        var random = Random.Shared;

        var pwdChars = new char[12];
        pwdChars[0] = 'M';
        pwdChars[1] = 'C';
        pwdChars[2] = 'L';
        pwdChars[3] = '@';
        pwdChars[4] = specials[random.Next(specials.Length)];
        pwdChars[5] = uppers[random.Next(uppers.Length)];
        pwdChars[6] = lowers[random.Next(lowers.Length)];
        pwdChars[7] = lowers[random.Next(lowers.Length)];
        pwdChars[8] = digits[random.Next(digits.Length)];
        pwdChars[9] = digits[random.Next(digits.Length)];
        pwdChars[10] = specials[random.Next(specials.Length)];
        pwdChars[11] = uppers[random.Next(uppers.Length)];

        return new string(pwdChars);
    }

    private static string? NormalizePhoneNumber(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var digitsOnly = new string(input.Where(char.IsDigit).ToArray());
        if (digitsOnly.Length == 10) return "+91" + digitsOnly;
        if (digitsOnly.Length == 12 && digitsOnly.StartsWith("91")) return "+" + digitsOnly;
        return input.Trim();
    }

    /// <inheritdoc/>
    public async Task<Result> DeactivateUserAsync(int userId, int deactivatedBy, CancellationToken ct = default)
    {
        var user = await _userRepository.GetByIdAsync(userId, ct);
        if (user is null)
            return Result.Failure("User not found.");

        if (!user.IsActive)
            return Result.Failure("User is already deactivated.");

        await _userRepository.DeactivateAsync(userId, ct);
        await _sessionService.InvalidateAllUserSessionsAsync(userId, ct);
        return Result.Success();
    }

    // ─── Departments (Main Categories) ───────────────────────────────────────────

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<DepartmentWithCountRecord>>> GetDepartmentsAsync(
        bool includeInactive = false,
        CancellationToken ct = default)
    {
        var departments = await _departmentRepository.GetAllWithCountsAsync(includeInactive, ct);
        return Result<IReadOnlyList<DepartmentWithCountRecord>>.Success(departments);
    }

    /// <inheritdoc/>
    public async Task<Result<int>> CreateDepartmentAsync(
        string name, string? code, int? zoneId, int createdBy, CancellationToken ct = default)
    {
        var trimmedName = name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedName))
            return Result<int>.Failure("Department name is required.");
        if (trimmedName.Length > 100)
            return Result<int>.Failure("Department name cannot exceed 100 characters.");

        if (await _departmentRepository.ExistsByNameAsync(trimmedName, excludeId: null, ct))
            return Result<int>.Failure($"A department named '{trimmedName}' already exists.");

        string? normalizedCode = null;
        if (!string.IsNullOrWhiteSpace(code))
        {
            normalizedCode = code.Trim().ToUpperInvariant();
            if (normalizedCode.Length > 10)
                return Result<int>.Failure("Department code cannot exceed 10 characters.");

            if (await _departmentRepository.ExistsByCodeAsync(normalizedCode, excludeId: null, ct))
                return Result<int>.Failure($"Department code '{normalizedCode}' is already in use.");
        }

        var departmentId = await _departmentRepository.CreateAsync(trimmedName, normalizedCode, zoneId, createdBy, ct);
        return Result<int>.Success(departmentId);
    }

    /// <inheritdoc/>
    public async Task<Result> UpdateDepartmentAsync(
        int departmentId, string name, string? code, int? zoneId, bool isActive, int updatedBy, CancellationToken ct = default)
    {
        var existing = await _departmentRepository.GetByIdAsync(departmentId, ct);
        if (existing is null)
            return Result.Failure("Department not found.");

        var trimmedName = name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedName))
            return Result.Failure("Department name is required.");
        if (trimmedName.Length > 100)
            return Result.Failure("Department name cannot exceed 100 characters.");

        if (await _departmentRepository.ExistsByNameAsync(trimmedName, excludeId: departmentId, ct))
            return Result.Failure($"A department named '{trimmedName}' already exists.");

        string? normalizedCode = null;
        if (!string.IsNullOrWhiteSpace(code))
        {
            normalizedCode = code.Trim().ToUpperInvariant();
            if (normalizedCode.Length > 10)
                return Result<int>.Failure("Department code cannot exceed 10 characters.");

            if (await _departmentRepository.ExistsByCodeAsync(normalizedCode, excludeId: departmentId, ct))
                return Result.Failure($"Department code '{normalizedCode}' is already in use.");
        }

        var updated = await _departmentRepository.UpdateAsync(
            departmentId, trimmedName, normalizedCode, zoneId, isActive, updatedBy, ct);

        return updated ? Result.Success() : Result.Failure("Failed to update department.");
    }

    /// <inheritdoc/>
    public async Task<Result> DeleteDepartmentAsync(int departmentId, int updatedBy, CancellationToken ct = default)
    {
        var existing = await _departmentRepository.GetByIdAsync(departmentId, ct);
        if (existing is null)
            return Result.Failure("Department not found.");

        if (existing.DocumentCount > 0)
            return Result.Failure("Cannot remove a department that has active documents assigned to it.");

        var result = await _departmentRepository.DeleteOrDeactivateAsync(departmentId, updatedBy, ct);
        return result.Found ? Result.Success() : Result.Failure("Department not found.");
    }

    // ─── Categories (Sub-Categories) ────────────────────────────────────────────

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<CategoryWithCountRecord>>> GetCategoriesAsync(
        int? departmentId = null,
        CancellationToken ct = default)
    {
        var categories = await _categoryRepository.GetAllWithDocumentCountAsync(departmentId, includeInactive: false, ct);
        return Result<IReadOnlyList<CategoryWithCountRecord>>.Success(categories);
    }

    /// <inheritdoc/>
    public async Task<Result<int>> CreateCategoryAsync(
        string name, string? namePa, string? description, string colorCode, int? departmentId, int createdBy, CancellationToken ct = default)
    {
        var trimmedName = name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedName))
            return Result<int>.Failure("Category name is required.");
        if (trimmedName.Length > 150)
            return Result<int>.Failure("Category name cannot exceed 150 characters.");

        if (departmentId is null or <= 0)
            return Result<int>.Failure("Department is required.");

        var department = await _departmentRepository.GetByIdAsync(departmentId.Value, ct);
        if (department is null || !department.IsActive)
            return Result<int>.Failure("Selected department was not found or is inactive.");

        if (await _categoryRepository.ExistsByNameAsync(trimmedName, departmentId, excludeId: null, ct))
            return Result<int>.Failure($"A category named '{trimmedName}' already exists in '{department.Name}'.");

        var categoryId = await _categoryRepository.CreateAsync(
            trimmedName, namePa, description, colorCode, ct, departmentId);

        return Result<int>.Success(categoryId);
    }

    /// <inheritdoc/>
    public async Task<Result> UpdateCategoryAsync(
        int categoryId, string name, string? namePa, string? description, string? colorCode, bool isActive, int? departmentId, CancellationToken ct = default)
    {
        var existing = await _categoryRepository.GetByIdAsync(categoryId, ct);
        if (existing is null)
            return Result.Failure("Category not found.");

        var trimmedName = name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedName))
            return Result.Failure("Category name is required.");
        if (trimmedName.Length > 150)
            return Result.Failure("Category name cannot exceed 150 characters.");

        var targetDepartmentId = departmentId is > 0 ? departmentId : existing.DepartmentId;
        if (targetDepartmentId is > 0)
        {
            var department = await _departmentRepository.GetByIdAsync(targetDepartmentId.Value, ct);
            if (department is null || !department.IsActive)
                return Result.Failure("Selected department was not found or is inactive.");
        }

        if (await _categoryRepository.ExistsByNameAsync(trimmedName, targetDepartmentId, excludeId: categoryId, ct))
            return Result.Failure($"A category named '{trimmedName}' already exists in the selected department.");

        var updated = await _categoryRepository.UpdateAsync(
            categoryId, trimmedName, namePa, description, colorCode ?? "#3B82F6", isActive, ct, targetDepartmentId);

        return updated ? Result.Success() : Result.Failure("Failed to update category.");
    }

    /// <inheritdoc/>
    public async Task<Result> DeleteCategoryAsync(int categoryId, CancellationToken ct = default)
    {
        var existing = await _categoryRepository.GetByIdAsync(categoryId, ct);
        if (existing is null)
            return Result.Failure("Category not found.");

        var withCounts = await _categoryRepository.GetAllWithDocumentCountAsync(ct);
        var catWithCount = withCounts.FirstOrDefault(c => c.Id == categoryId);

        if (catWithCount is not null && catWithCount.DocumentCount > 0)
            return Result.Failure("Cannot remove a category that has active documents assigned to it.");

        var removed = await _categoryRepository.DeactivateAsync(categoryId, ct);
        return removed ? Result.Success() : Result.Failure("Failed to remove category.");
    }

    // ─── Sub-Categories ─────────────────────────────────────────────────────────

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<SubCategoryWithCountRecord>>> GetSubCategoriesAsync(
        int? categoryId = null, int? departmentId = null, CancellationToken ct = default)
    {
        var items = await _subCategoryRepository.GetAllWithDocumentCountAsync(categoryId, departmentId, includeInactive: false, ct);
        return Result<IReadOnlyList<SubCategoryWithCountRecord>>.Success(items);
    }

    /// <inheritdoc/>
    public async Task<Result<int>> CreateSubCategoryAsync(
        string name, string? description, int? categoryId, int createdBy, CancellationToken ct = default)
    {
        var trimmedName = name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedName))
            return Result<int>.Failure("Sub-category name is required.");
        if (trimmedName.Length > 150)
            return Result<int>.Failure("Sub-category name cannot exceed 150 characters.");

        if (categoryId is null or <= 0)
            return Result<int>.Failure("Category is required.");

        var category = await _categoryRepository.GetByIdAsync(categoryId.Value, ct);
        if (category is null || !category.IsActive)
            return Result<int>.Failure("Selected category was not found or is inactive.");

        if (await _subCategoryRepository.ExistsByNameAsync(categoryId.Value, trimmedName, excludeId: null, ct))
            return Result<int>.Failure($"A sub-category named '{trimmedName}' already exists in '{category.Name}'.");

        var subCategoryId = await _subCategoryRepository.CreateAsync(categoryId.Value, trimmedName, description, ct);
        return Result<int>.Success(subCategoryId);
    }

    /// <inheritdoc/>
    public async Task<Result> UpdateSubCategoryAsync(
        int subCategoryId, string name, string? description, bool isActive, int? categoryId, CancellationToken ct = default)
    {
        var existing = await _subCategoryRepository.GetByIdAsync(subCategoryId, ct);
        if (existing is null)
            return Result.Failure("Sub-category not found.");

        var trimmedName = name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedName))
            return Result.Failure("Sub-category name is required.");
        if (trimmedName.Length > 150)
            return Result.Failure("Sub-category name cannot exceed 150 characters.");

        var targetCategoryId = categoryId is > 0 ? categoryId.Value : existing.CategoryId;
        var category = await _categoryRepository.GetByIdAsync(targetCategoryId, ct);
        if (category is null || !category.IsActive)
            return Result.Failure("Selected category was not found or is inactive.");

        if (await _subCategoryRepository.ExistsByNameAsync(targetCategoryId, trimmedName, excludeId: subCategoryId, ct))
            return Result.Failure($"A sub-category named '{trimmedName}' already exists in the selected category.");

        var updated = await _subCategoryRepository.UpdateAsync(subCategoryId, trimmedName, description, isActive, targetCategoryId, ct);
        return updated ? Result.Success() : Result.Failure("Failed to update sub-category.");
    }

    /// <inheritdoc/>
    public async Task<Result> DeleteSubCategoryAsync(int subCategoryId, CancellationToken ct = default)
    {
        var existing = await _subCategoryRepository.GetByIdAsync(subCategoryId, ct);
        if (existing is null)
            return Result.Failure("Sub-category not found.");

        var withCounts = await _subCategoryRepository.GetAllWithDocumentCountAsync(ct: ct);
        var item = withCounts.FirstOrDefault(s => s.Id == subCategoryId);
        if (item is not null && item.DocumentCount > 0)
            return Result.Failure("Cannot remove a sub-category that has active documents assigned to it.");

        var removed = await _subCategoryRepository.DeactivateAsync(subCategoryId, ct);
        return removed ? Result.Success() : Result.Failure("Failed to remove sub-category.");
    }

    // ─── Zones ──────────────────────────────────────────────────────────────────

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<ZoneWithCountRecord>>> GetZonesAsync(
        bool includeInactive = false, CancellationToken ct = default)
    {
        var zones = await _zoneRepository.GetAllWithCountsAsync(includeInactive, ct);
        return Result<IReadOnlyList<ZoneWithCountRecord>>.Success(zones);
    }

    /// <inheritdoc/>
    public async Task<Result<int>> CreateZoneAsync(
        string name, string? code, int createdBy, CancellationToken ct = default)
    {
        var trimmedName = name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedName))
            return Result<int>.Failure("Zone name is required.");
        if (trimmedName.Length > 100)
            return Result<int>.Failure("Zone name cannot exceed 100 characters.");

        if (await _zoneRepository.ExistsByNameAsync(trimmedName, excludeId: null, ct))
            return Result<int>.Failure($"A zone named '{trimmedName}' already exists.");

        string? normalizedCode = null;
        if (!string.IsNullOrWhiteSpace(code))
        {
            normalizedCode = code.Trim().ToUpperInvariant();
            if (normalizedCode.Length > 10)
                return Result<int>.Failure("Zone code cannot exceed 10 characters.");

            if (await _zoneRepository.ExistsByCodeAsync(normalizedCode, excludeId: null, ct))
                return Result<int>.Failure($"Zone code '{normalizedCode}' is already in use.");
        }

        var zoneId = await _zoneRepository.CreateAsync(trimmedName, normalizedCode, createdBy, ct);
        return Result<int>.Success(zoneId);
    }

    /// <inheritdoc/>
    public async Task<Result> UpdateZoneAsync(
        int zoneId, string name, string? code, bool isActive, int updatedBy, CancellationToken ct = default)
    {
        var existing = await _zoneRepository.GetByIdAsync(zoneId, ct);
        if (existing is null)
            return Result.Failure("Zone not found.");

        var trimmedName = name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedName))
            return Result.Failure("Zone name is required.");
        if (trimmedName.Length > 100)
            return Result.Failure("Zone name cannot exceed 100 characters.");

        if (await _zoneRepository.ExistsByNameAsync(trimmedName, excludeId: zoneId, ct))
            return Result.Failure($"A zone named '{trimmedName}' already exists.");

        string? normalizedCode = null;
        if (!string.IsNullOrWhiteSpace(code))
        {
            normalizedCode = code.Trim().ToUpperInvariant();
            if (normalizedCode.Length > 10)
                return Result.Failure("Zone code cannot exceed 10 characters.");

            if (await _zoneRepository.ExistsByCodeAsync(normalizedCode, excludeId: zoneId, ct))
                return Result.Failure($"Zone code '{normalizedCode}' is already in use.");
        }

        var updated = await _zoneRepository.UpdateAsync(zoneId, trimmedName, normalizedCode, isActive, updatedBy, ct);
        return updated ? Result.Success() : Result.Failure("Failed to update zone.");
    }

    /// <inheritdoc/>
    public async Task<Result> DeleteZoneAsync(int zoneId, int updatedBy, CancellationToken ct = default)
    {
        var existing = await _zoneRepository.GetByIdAsync(zoneId, ct);
        if (existing is null)
            return Result.Failure("Zone not found.");

        if (existing.DocumentCount > 0)
            return Result.Failure("Cannot remove a zone that has active documents assigned to it.");

        var result = await _zoneRepository.DeleteOrDeactivateAsync(zoneId, updatedBy, ct);
        return result.Found ? Result.Success() : Result.Failure("Zone not found.");
    }

    // ─── Wards (Blocks) ─────────────────────────────────────────────────────────

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<WardWithCountRecord>>> GetAllWardsWithCountsAsync(
        int? zoneId = null, bool includeInactive = false, CancellationToken ct = default)
    {
        var wards = await _wardRepository.GetAllWithCountsAsync(zoneId, includeInactive, ct);
        return Result<IReadOnlyList<WardWithCountRecord>>.Success(wards);
    }

    /// <inheritdoc/>
    public async Task<Result<PagedResult<WardRecord>>> GetWardsAsync(
        PaginationParams pagination, int? zoneId, bool? isActive, CancellationToken ct = default)
    {
        var result = await _wardRepository.GetPagedAsync(
            pagination, new WardFilterParams { ZoneId = zoneId, IsActive = isActive }, ct);
        return Result<PagedResult<WardRecord>>.Success(result);
    }

    /// <inheritdoc/>
    public async Task<Result<int>> CreateWardAsync(string wardNumber, string wardName, int zoneId, int createdBy, CancellationToken ct = default)
    {
        var trimmedName = wardName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedName))
            return Result<int>.Failure("Location name is required.");
        if (trimmedName.Length > 100)
            return Result<int>.Failure("Location name cannot exceed 100 characters.");

        if (zoneId > 0)
        {
            var zone = await _zoneRepository.GetByIdAsync(zoneId, ct);
            if (zone is null || !zone.IsActive)
                return Result<int>.Failure("Selected company was not found or is inactive.");
        }

        if (await _wardRepository.ExistsByNameAsync(zoneId, trimmedName, excludeId: null, ct))
            return Result<int>.Failure($"A location named '{trimmedName}' already exists.");

        if (!int.TryParse(wardNumber, out var wNumber) || wNumber <= 0)
            return Result<int>.Failure("Invalid location number.");

        var wardId = await _wardRepository.CreateAsync(zoneId, wNumber, trimmedName, ct, createdBy);
        return Result<int>.Success(wardId);
    }

    /// <inheritdoc/>
    public async Task<Result> UpdateWardAsync(
        int wardId, string wardNumber, string wardName, CancellationToken ct = default,
        int? zoneId = null, bool? isActive = null, int updatedBy = 0)
    {
        var existing = await _wardRepository.GetByIdAsync(wardId, ct);
        if (existing is null)
            return Result.Failure("Location not found.");

        var trimmedName = wardName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedName))
            return Result.Failure("Location name is required.");
        if (trimmedName.Length > 100)
            return Result.Failure("Location name cannot exceed 100 characters.");

        var targetZoneId = zoneId is > 0 ? zoneId.Value : existing.ZoneId;
        if (await _wardRepository.ExistsByNameAsync(targetZoneId, trimmedName, excludeId: wardId, ct))
            return Result.Failure($"A location named '{trimmedName}' already exists.");

        if (!int.TryParse(wardNumber, out var wNumber) || wNumber <= 0)
            return Result.Failure("Invalid location number.");

        var updated = await _wardRepository.UpdateAsync(wardId, wNumber, trimmedName, ct, zoneId is > 0 ? zoneId.Value : null, isActive, updatedBy);
        return updated ? Result.Success() : Result.Failure("Failed to update location.");
    }

    /// <inheritdoc/>
    public async Task<Result> ActivateWardAsync(int wardId, CancellationToken ct = default)
    {
        var existing = await _wardRepository.GetByIdAsync(wardId, ct);
        if (existing is null)
            return Result.Failure("Block not found.");

        var activated = await _wardRepository.ActivateAsync(wardId, ct);
        return activated ? Result.Success() : Result.Failure("Failed to activate block.");
    }

    /// <inheritdoc/>
    public async Task<Result> DeactivateWardAsync(int wardId, CancellationToken ct = default)
    {
        var existing = await _wardRepository.GetByIdAsync(wardId, ct);
        if (existing is null)
            return Result.Failure("Block not found.");

        var removed = await _wardRepository.DeactivateAsync(wardId, ct);
        return removed ? Result.Success() : Result.Failure("Failed to remove block.");
    }

    // ─── IP Whitelist ────────────────────────────────────────────────────────────

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<IpWhitelistRecord>>> GetIpWhitelistAsync(CancellationToken ct = default)
    {
        var list = await _ipWhitelistRepository.GetAllActiveAsync(ct);
        return Result<IReadOnlyList<IpWhitelistRecord>>.Success(list);
    }

    /// <inheritdoc/>
    public async Task<Result<int>> AddIpWhitelistAsync(
        string ipAddress, string? description, int addedBy, CancellationToken ct = default)
    {
        var isAllowed = await _ipWhitelistRepository.IsIpAllowedAsync(ipAddress, ct);
        if (isAllowed)
            return Result<int>.Failure($"IP '{ipAddress}' is already in the whitelist.");

        var id = await _ipWhitelistRepository.AddAsync(ipAddress, description, addedBy, ct);
        return Result<int>.Success(id);
    }

    /// <inheritdoc/>
    public async Task<Result> RemoveIpWhitelistAsync(int entryId, CancellationToken ct = default)
    {
        await _ipWhitelistRepository.DeactivateAsync(entryId, ct);
        return Result.Success();
    }

    // ─── Retention Policies ──────────────────────────────────────────────────────

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<RetentionPolicyRecord>>> GetRetentionPoliciesAsync(CancellationToken ct = default)
    {
        var policies = await _retentionPolicyRepository.GetAllActiveAsync(ct);
        return Result<IReadOnlyList<RetentionPolicyRecord>>.Success(policies);
    }

    /// <inheritdoc/>
    public async Task<Result<int>> ConfigureRetentionPolicyAsync(
        int categoryId, int retentionDays, string? action, int configuredBy, CancellationToken ct = default)
    {
        var existing = await _retentionPolicyRepository.GetByCategoryIdAsync(categoryId, ct);
        if (existing is null)
        {
            var id = await _retentionPolicyRepository.CreateAsync(
                categoryId, retentionDays, action ?? "Archive", configuredBy, ct);
            return Result<int>.Success(id);
        }
        else
        {
            await _retentionPolicyRepository.UpdateAsync(
                existing.Id, retentionDays, action ?? "Archive", true, ct);
            return Result<int>.Success(existing.Id);
        }
    }
}
