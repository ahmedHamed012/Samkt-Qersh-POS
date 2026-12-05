namespace FishRestaurant.Shared;

/// <summary>Well-known machine-wide locations. Overridable through <c>FISHPOS_DATA_DIR</c> (tests, dev).</summary>
public static class AppPaths
{
    public const string ProductFolderName = "FishRestaurant";

    public static string DataDirectory
    {
        get
        {
            var overridden = Environment.GetEnvironmentVariable("FISHPOS_DATA_DIR");
            return string.IsNullOrWhiteSpace(overridden)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), ProductFolderName)
                : overridden;
        }
    }

    public static string LogsDirectory => Path.Combine(DataDirectory, "logs");

    public static string StationConfigFile => Path.Combine(DataDirectory, "station.json");
}
