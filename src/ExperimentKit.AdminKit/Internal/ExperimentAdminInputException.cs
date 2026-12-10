namespace ExperimentKit.AdminKit.Internal;

/// <summary>
/// An input of a module write is not valid (for example no reason). The write did not run and no
/// audit entry is written. <see cref="MessageKey"/> is a key of the module resources.
/// </summary>
internal sealed class ExperimentAdminInputException(string messageKey) : Exception(messageKey)
{
    public string MessageKey { get; } = messageKey;
}
