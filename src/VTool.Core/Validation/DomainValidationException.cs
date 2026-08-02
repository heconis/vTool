namespace VTool.Core.Validation;

public sealed class DomainValidationException : Exception
{
    public DomainValidationException(IEnumerable<string> errors)
        : base(string.Join(" ", errors))
    {
        Errors = errors.ToArray();
    }

    public IReadOnlyList<string> Errors { get; }
}

public sealed class UnsupportedSchemaVersionException : Exception
{
    public UnsupportedSchemaVersionException(string documentName, int actualVersion, int currentVersion)
        : base($"{documentName} schema version {actualVersion} is newer than supported version {currentVersion}.")
    {
        DocumentName = documentName;
        ActualVersion = actualVersion;
        CurrentVersion = currentVersion;
    }

    public string DocumentName { get; }

    public int ActualVersion { get; }

    public int CurrentVersion { get; }
}
