namespace UbbEvents.Web.Hosting;

public static class DemoDataSwitch
{
    public static bool IsOn(IHostEnvironment environment, IConfiguration configuration) =>
        environment.IsDevelopment() && configuration.GetValue<bool>("DemoData:Enabled");
}