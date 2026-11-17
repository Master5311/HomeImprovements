namespace HomeImprovements.Web.Services;

/// <summary>
/// A business rule was violated. The message is Czech and meant to be shown to the user as it is
/// (in a snackbar or a dialog). Anything else is an unexpected error.
/// </summary>
public class DomainException(string message) : Exception(message);
