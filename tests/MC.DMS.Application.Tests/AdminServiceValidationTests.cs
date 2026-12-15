using FluentAssertions;
using MC.DMS.Application.Interfaces;
using MC.DMS.Application.Services;
using MC.DMS.Domain.Interfaces;
using MC.DMS.SharedKernel.Constants;
using NSubstitute;
using Xunit;

namespace MC.DMS.Application.Tests;

public class AdminServiceValidationTests
{
    private readonly IUserRepository _userRepository = Substitute.For<IUserRepository>();
    private readonly ICategoryRepository _categoryRepository = Substitute.For<ICategoryRepository>();
    private readonly IWardRepository _wardRepository = Substitute.For<IWardRepository>();
    private readonly IIpWhitelistRepository _ipWhitelistRepository = Substitute.For<IIpWhitelistRepository>();
    private readonly IRetentionPolicyRepository _retentionPolicyRepository = Substitute.For<IRetentionPolicyRepository>();
    private readonly IPasswordHasher _passwordHasher = Substitute.For<IPasswordHasher>();
    private readonly INotificationService _notificationService = Substitute.For<INotificationService>();
    private readonly ISessionService _sessionService = Substitute.For<ISessionService>();

    private readonly AdminService _sut;

    public AdminServiceValidationTests()
    {
        _passwordHasher.Hash(Arg.Any<string>()).Returns(("hashed_password", "salt"));
        _userRepository.GetByUsernameAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns((UserRecord?)null);
        _userRepository.CreateAsync(Arg.Any<CreateUserParams>(), Arg.Any<CancellationToken>())
            .Returns(101);

        _sut = new AdminService(
            _userRepository,
            _categoryRepository,
            _wardRepository,
            _ipWhitelistRepository,
            _retentionPolicyRepository,
            _passwordHasher,
            _notificationService,
            _sessionService);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task CreateUserAsync_ShouldFail_WhenUsernameIsWhitespaceOrEmpty(string? username)
    {
        var result = await _sut.CreateUserAsync(
            username!, "valid@test.com", "9876543210", null,
            "Password123!", 1, null, null, "John Doe", "en", 1);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Contain("Username is required");
    }

    [Theory]
    [InlineData("john doe")]
    [InlineData(" john")]
    [InlineData("john ")]
    public async Task CreateUserAsync_ShouldFail_WhenUsernameContainsSpaces(string username)
    {
        var result = await _sut.CreateUserAsync(
            username, "valid@test.com", "9876543210", null,
            "Password123!", 1, null, null, "John Doe", "en", 1);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Contain("cannot contain spaces");
    }

    [Fact]
    public async Task CreateUserAsync_ShouldFail_WhenUsernameExceedsMaxLength()
    {
        var longUsername = new string('a', ValidationConstants.UsernameMaxLength + 1); // 31 characters
        var result = await _sut.CreateUserAsync(
            longUsername, "valid@test.com", "9876543210", null,
            "Password123!", 1, null, null, "John Doe", "en", 1);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Contain("between 3 and 30 characters");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task CreateUserAsync_ShouldFail_WhenFullNameIsWhitespaceOrEmpty(string? fullName)
    {
        var result = await _sut.CreateUserAsync(
            "johndoe", "valid@test.com", "9876543210", null,
            "Password123!", 1, null, null, fullName!, "en", 1);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Contain("Full name is required and cannot be only spaces");
    }

    [Fact]
    public async Task CreateUserAsync_ShouldAllow_FullNameWithInternalSpaces()
    {
        var result = await _sut.CreateUserAsync(
            "johndoe", "valid@test.com", "9876543210", null,
            "Password123!", 1, null, null, "John Doe", "en", 1);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task CreateUserAsync_ShouldFail_WhenFullNameExceedsMaxLength()
    {
        var longFullName = new string('a', ValidationConstants.FullNameMaxLength + 1); // 51 characters
        var result = await _sut.CreateUserAsync(
            "johndoe", "valid@test.com", "9876543210", null,
            "Password123!", 1, null, null, longFullName, "en", 1);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Contain("between 2 and 50 characters");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task CreateUserAsync_ShouldFail_WhenEmailIsWhitespaceOrEmpty(string? email)
    {
        var result = await _sut.CreateUserAsync(
            "johndoe", email!, "9876543210", null,
            "Password123!", 1, null, null, "John Doe", "en", 1);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Contain("Email is required");
    }

    [Theory]
    [InlineData("user @domain.com")]
    [InlineData("user@ domain.com")]
    [InlineData("user@domain .com")]
    public async Task CreateUserAsync_ShouldFail_WhenEmailContainsSpaces(string email)
    {
        var result = await _sut.CreateUserAsync(
            "johndoe", email, "9876543210", null,
            "Password123!", 1, null, null, "John Doe", "en", 1);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Contain("cannot contain spaces");
    }

    [Theory]
    [InlineData("plainaddress")]
    [InlineData("missing@domain")]
    [InlineData("@missinguser.com")]
    [InlineData("missing.tld@domain.")]
    public async Task CreateUserAsync_ShouldFail_WhenEmailIsMalformed(string email)
    {
        var result = await _sut.CreateUserAsync(
            "johndoe", email, "9876543210", null,
            "Password123!", 1, null, null, "John Doe", "en", 1);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Contain("Invalid email address format");
    }

    [Fact]
    public async Task CreateUserAsync_ShouldFail_WhenEmailExceedsMaxLength()
    {
        var longEmail = new string('a', 25) + "@test.com"; // 34 characters, exceeds 30
        var result = await _sut.CreateUserAsync(
            "johndoe", longEmail, "9876543210", null,
            "Password123!", 1, null, null, "John Doe", "en", 1);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Contain("cannot exceed 30 characters");
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("abcdefghij")]
    [InlineData("12345678901")]
    public async Task CreateUserAsync_ShouldFail_WhenPhoneIsInvalid(string phone)
    {
        var result = await _sut.CreateUserAsync(
            "johndoe", "valid@test.com", phone, null,
            "Password123!", 1, null, null, "John Doe", "en", 1);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Contain("Phone number must be a valid 10-digit number");
    }
}
