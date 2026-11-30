namespace Eterna.Infrastructure.Persistence;

public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    /// <summary>
    /// Enables automatic EF Core migrations and client catalog seeding on startup.
    /// Honored exclusively in the Development environment; always ignored in Staging and Production.
    /// </summary>
    public bool AutoInitializeInDevelopment { get; set; }
}
