namespace JetBrainsLicenseServer.Web.Services;

internal sealed class SaveOperationGuard
{
    private int _session;
    private bool _busy;

    public bool IsBusy => _busy;

    public void Reset()
    {
        _session++;
        _busy = false;
    }

    public int Begin()
    {
        _busy = true;
        return _session;
    }

    public bool TryComplete(int session)
    {
        if (session != _session)
        {
            return false;
        }

        _busy = false;
        return true;
    }
}
