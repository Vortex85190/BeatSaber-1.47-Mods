using HRCounter.Data.DataSources.Base;

namespace HRCounter.Data.DataSources;

internal sealed class YURMod : DataSource
{
    protected override void Start()
    {
        // YUR.Fit.Unity is not available on Beat Saber 1.47.0
    }

    protected override void Stop()
    {
    }
}
