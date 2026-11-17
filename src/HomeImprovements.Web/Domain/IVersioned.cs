namespace HomeImprovements.Web.Domain;

/// <summary>
/// An entity that two admins might edit at the same time. <see cref="Version"/> gets a new value on every save
/// (see <c>ApplicationDbContext</c>), and an edit that started from an older value is refused instead of silently
/// overwriting the other admin's change. An app-managed GUID is used instead of SQL Server's rowversion because it
/// behaves the same in every database, including the one the tests use.
/// </summary>
public interface IVersioned
{
    Guid Version { get; set; }
}
