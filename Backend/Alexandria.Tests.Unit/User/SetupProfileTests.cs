using Alexandria.Common;
using Alexandria.Common.Exceptions.Users;
using Alexandria.Common.Repositories;
using Alexandria.Common.Services;
using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Services.User;
using AwesomeAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Alexandria.Tests.Unit.User;

public class SetupProfileTests
{
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly IUserRepository _users = Substitute.For<IUserRepository>();
    private readonly UserManagementService _sut;
    private readonly Guid _userId = Guid.NewGuid();

    public SetupProfileTests()
    {
        var userManager = Substitute.For<UserManager<ApplicationUser>>(
            Substitute.For<IUserStore<ApplicationUser>>(),
            Substitute.For<IOptions<IdentityOptions>>(),
            Substitute.For<IPasswordHasher<ApplicationUser>>(),
            Array.Empty<IUserValidator<ApplicationUser>>(),
            Array.Empty<IPasswordValidator<ApplicationUser>>(),
            Substitute.For<ILookupNormalizer>(),
            Substitute.For<IdentityErrorDescriber>(),
            Substitute.For<IServiceProvider>(),
            Substitute.For<ILogger<UserManager<ApplicationUser>>>());

        _unitOfWork.Users.Returns(_users);
        _sut = new UserManagementService(userManager, _unitOfWork, Substitute.For<IContentStorageService>());
    }

    private void AdvanceSucceeds(bool advanced) =>
        _users.AdvanceOnboardingAsync(_userId, OnboardingStep.CompleteProfile, OnboardingStep.Tour,
                Arg.Any<CancellationToken>())
            .Returns(advanced);

    [Fact]
    public async Task profile_step_advances_to_the_tour()
    {
        var ct = TestContext.Current.CancellationToken;
        AdvanceSucceeds(true);

        await _sut.SetupProfileAsync(_userId, ct);

        await _users.DidNotReceive().GetOnboardingStatusAsync(_userId, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(OnboardingStep.Tour)]
    [InlineData(OnboardingStep.Done)]
    public async Task repeat_after_moving_on_keeps_the_step(OnboardingStep current)
    {
        var ct = TestContext.Current.CancellationToken;
        AdvanceSucceeds(false);
        _users.GetOnboardingStatusAsync(_userId, Arg.Any<CancellationToken>()).Returns(current);

        var act = () => _sut.SetupProfileAsync(_userId, ct);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task account_without_its_own_password_is_refused()
    {
        var ct = TestContext.Current.CancellationToken;
        AdvanceSucceeds(false);
        _users.GetOnboardingStatusAsync(_userId, Arg.Any<CancellationToken>())
            .Returns(OnboardingStep.SetPassword);

        var act = () => _sut.SetupProfileAsync(_userId, ct);

        await act.Should().ThrowAsync<OnboardingStepMismatchException>();
    }

    [Fact]
    public async Task missing_account_is_not_found()
    {
        var ct = TestContext.Current.CancellationToken;
        AdvanceSucceeds(false);
        _users.GetOnboardingStatusAsync(_userId, Arg.Any<CancellationToken>())
            .Returns((OnboardingStep?)null);

        var act = () => _sut.SetupProfileAsync(_userId, ct);

        await act.Should().ThrowAsync<UserNotFoundException>();
    }
}
