namespace NanoInstaller.Studio;

internal sealed record StartupLabels(StudioLabels Studio)
{
    public string ExampleName => Studio.Get("Startup.ExampleName");
    public string Recent => Studio.Get("Startup.Recent");
    public string Search => Studio.Get("Startup.Search");
    public string NoProjects => Studio.Get("Startup.NoProjects");
    public string NoResults => Studio.Get("Startup.NoResults");
    public string Unavailable => Studio.Get("Startup.Unavailable");
    public string Remove => Studio.Get("Startup.Remove");
    public string HistoryError => Studio.Get("Startup.HistoryError");
    public string NewProject => Studio.Get("Startup.NewProject");
    public string Create => Studio.Get("Startup.Create");
    public string Name => Studio.Get("Startup.Name");
    public string Id => Studio.Get("Startup.Id");
    public string Publisher => Studio.Get("Startup.Publisher");
    public string Entry => Studio.Get("Startup.Entry");
    public string Location => Studio.Get("Startup.Location");
    public string Payload => Studio.Get("Startup.Payload");
    public string PickExecutable => Studio.Get("Startup.PickExecutable");
    public string Conflict => Studio.Get("Startup.Conflict");
    public string BadId => Studio.Get("Startup.BadId");
    public string BadFolder => Studio.Get("Startup.BadFolder");
    public string BadEntry => Studio.Get("Startup.BadEntry");
    public string Failed => Studio.Get("Startup.Failed");
}
