using Folio.Application.Common.Interfaces;

namespace Folio.Infrastructure.Tests;

public class UpdatePolicyTests
{
    [Theory]
    [InlineData(true, UpdateState.Idle, true)]
    [InlineData(true, UpdateState.UpToDate, true)]
    [InlineData(true, UpdateState.Failed, true)]
    [InlineData(true, UpdateState.Checking, false)]
    [InlineData(true, UpdateState.Downloading, false)]
    [InlineData(true, UpdateState.Ready, false)]
    [InlineData(true, UpdateState.Unavailable, false)]
    [InlineData(false, UpdateState.Idle, false)]
    public void AutomaticChecks_RespectTheSettingAndTheCurrentState(bool enabled, UpdateState state, bool expected) =>
        Assert.Equal(expected, UpdatePolicy.ShouldCheckAutomatically(enabled, state));

    [Fact]
    public void FirstCheck_WaitsSoStartUpStaysQuiet() => Assert.True(UpdatePolicy.StartupDelay >= TimeSpan.FromSeconds(30));
}
