using JetBrainsLicenseServer.Web.Services;

namespace JetBrainsLicenseServer.Tests.Web;

public sealed class SaveOperationGuardTests
{
    [Fact]
    public void BeginThenTryComplete_ClearsBusyState()
    {
        var guard = new SaveOperationGuard();

        int session = guard.Begin();

        Assert.True(guard.IsBusy);
        Assert.True(guard.TryComplete(session));
        Assert.False(guard.IsBusy);
    }

    [Fact]
    public void ResetDuringSave_DiscardsStaleCompletion()
    {
        var guard = new SaveOperationGuard();
        int session = guard.Begin();

        guard.Reset();

        Assert.False(guard.IsBusy);
        Assert.False(guard.TryComplete(session));
        Assert.False(guard.IsBusy);
    }

    [Fact]
    public void StaleCompletionAfterReopen_DoesNotClearNewSaveOrApply()
    {
        var guard = new SaveOperationGuard();
        int firstSession = guard.Begin();

        guard.Reset();
        int reopenedSession = guard.Begin();

        Assert.NotEqual(firstSession, reopenedSession);
        Assert.False(guard.TryComplete(firstSession));
        Assert.True(guard.IsBusy);
        Assert.True(guard.TryComplete(reopenedSession));
        Assert.False(guard.IsBusy);
    }
}
