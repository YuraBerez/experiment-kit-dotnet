namespace ExperimentKit.Tests;

/// <summary>Finds the root of the repository (the folder with the solution file) from the test output.</summary>
internal static class SourceRoot
{
    public static string Find()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "ExperimentKit.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("The repository root (ExperimentKit.slnx) was not found above the test output.");
    }
}
